// Windows 에 묻는 것: 드라이브 종류, 휴지통 크기와 한도, 잠긴 파일, 배터리, 디스크, 그리고 IFileOperation 으로 휴지통 보내기.
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Sseuksak.Core;

public enum DriveKind { Fixed, Removable, Network, Other }

/// 그 드라이브의 휴지통. Enabled 가 false 이면(설정에서 "바로 제거" 를 골랐으면) 아무것도 옮기지 않는다.
public sealed record RecycleBinInfo(bool Enabled, long CapacityBytes);

public sealed record Disk(long Free, long Total);

public sealed record Power(int? Battery, bool Charging);

[SupportedOSPlatform("windows")]
public static partial class Platform
{
    // ---------- 드라이브 ----------

    const uint DRIVE_REMOVABLE = 2, DRIVE_FIXED = 3, DRIVE_REMOTE = 4;

    [LibraryImport("kernel32.dll", EntryPoint = "GetDriveTypeW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint GetDriveType(string root);

    /// 내부 고정 드라이브인지. USB·SD 처럼 꽂는 드라이브는 GetDriveType 이 Fixed 라고 해도 연결 방식(버스)으로 다시 본다.
    public static DriveKind GetDriveKind(string path)
    {
        if (path.StartsWith(@"\\")) return DriveKind.Network;
        var root = Path.GetPathRoot(path);
        if (string.IsNullOrEmpty(root) || root.Length < 2 || root[1] != ':') return DriveKind.Other;
        root = root[..2] + "\\";
        switch (GetDriveType(root))
        {
            case DRIVE_REMOTE: return DriveKind.Network;
            case DRIVE_REMOVABLE: return DriveKind.Removable;
            case DRIVE_FIXED: break;
            default: return DriveKind.Other;
        }
        return BusType(root[0]) switch
        {
            null => DriveKind.Fixed,
            // USB(7), SD(12), MMC(13), 1394(4) 는 꽂았다 뺐다 하는 드라이브
            7 or 12 or 13 or 4 => DriveKind.Removable,
            _ => DriveKind.Fixed,
        };
    }

    [StructLayout(LayoutKind.Sequential)]
    struct STORAGE_PROPERTY_QUERY { public int PropertyId; public int QueryType; public byte Additional; }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sec, uint disposition, uint flags, IntPtr template);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool DeviceIoControl(SafeFileHandle h, uint code, void* inBuf, int inSize, void* outBuf, int outSize, out int returned, IntPtr overlapped);

    /// 드라이브의 연결 방식. 관리자 권한 없이 볼 수 있다(접근 권한 0 으로 연다). 못 읽으면 null.
    static unsafe int? BusType(char letter)
    {
        using var h = CreateFile($@"\\.\{letter}:", 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        if (h.IsInvalid) return null;
        var q = new STORAGE_PROPERTY_QUERY { PropertyId = 0, QueryType = 0 };
        var buf = stackalloc byte[1024];
        if (!DeviceIoControl(h, 0x2D1400 /* IOCTL_STORAGE_QUERY_PROPERTY */, &q, sizeof(STORAGE_PROPERTY_QUERY), buf, 1024, out var n, IntPtr.Zero) || n < 32) return null;
        // STORAGE_DEVICE_DESCRIPTOR: ... RemovableMedia(10), ... BusType(28)
        if (buf[10] != 0) return 7;
        return *(int*)(buf + 28);
    }

    // ---------- 휴지통 ----------

    [LibraryImport("kernel32.dll", EntryPoint = "GetVolumeNameForVolumeMountPointW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetVolumeNameForVolumeMountPoint(string mountPoint, [Out] char[] name, int size);

    /// 그 드라이브 휴지통의 한도와 켜짐 여부. Windows 휴지통 속성 창의 값(HKCU\...\BitBucket\Volume\{GUID}).
    public static RecycleBinInfo GetRecycleBinInfo(string path)
    {
        var root = Path.GetPathRoot(path) ?? "C:\\";
        long total = 0;
        try { total = new DriveInfo(root).TotalSize; } catch { }

        // 정책으로 휴지통을 끈 경우
        using (var pol = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer"))
            if (pol?.GetValue("NoRecycleFiles") is int nr && nr != 0) return new(false, 0);

        var name = new char[64];
        string? guid = null;
        if (GetVolumeNameForVolumeMountPoint(root, name, name.Length))
        {
            var s = new string(name).TrimEnd('\0');
            int a = s.IndexOf('{'), b = s.IndexOf('}');
            if (a >= 0 && b > a) guid = s[a..(b + 1)];
        }
        // 값이 없으면 Windows 기본값(드라이브의 약 5%)으로 본다
        long capacity = total / 20;
        bool enabled = true;
        if (guid != null)
        {
            using var k = Registry.CurrentUser.OpenSubKey($@"Software\Microsoft\Windows\CurrentVersion\Explorer\BitBucket\Volume\{guid}");
            if (k?.GetValue("NukeOnDelete") is int nuke && nuke != 0) enabled = false;
            if (k?.GetValue("MaxCapacity") is int mb && mb > 0) capacity = (long)mb * 1024 * 1024;
        }
        return new(enabled && capacity > 0, capacity);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SHQUERYRBINFO { public int cbSize; public long i64Size; public long i64NumItems; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHQueryRecycleBin(string? rootPath, ref SHQUERYRBINFO info);

    /// 모든 드라이브 휴지통에 든 크기와 개수. 세기만 하고 비우지 않는다.
    public static (long Size, long Count)? QueryRecycleBin()
    {
        var info = new SHQUERYRBINFO { cbSize = Marshal.SizeOf<SHQUERYRBINFO>() };
        return SHQueryRecycleBin(null, ref info) == 0 ? (info.i64Size, info.i64NumItems) : null;
    }

    // ---------- 잠긴 파일 ----------

    const uint DELETE = 0x00010000, FILE_SHARE_ALL = 7, OPEN_EXISTING = 3;
    const uint FILE_FLAG_BACKUP_SEMANTICS = 0x02000000, FILE_FLAG_OPEN_REPARSE_POINT = 0x00200000;

    /// 다른 프로그램이 쓰고 있어서 옮길 수 없는 파일. 지울 권한을 달라고 열어 보고, 막히면 잠긴 것으로 본다.
    public static bool IsFileLocked(string path)
    {
        using var h = CreateFile(path, DELETE, FILE_SHARE_ALL, IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero);
        if (!h.IsInvalid) return false;
        var err = Marshal.GetLastPInvokeError();
        return err is not (2 or 3); // 없어진 파일은 잠긴 게 아니다
    }

    /// 폴더는 안의 파일이 하나라도 잠겨 있으면 잠긴 것으로 본다(통째로 옮길 수 없다).
    public static bool IsLocked(string path)
    {
        if (File.Exists(path)) return IsFileLocked(path);
        if (!Directory.Exists(path)) return false;
        if (IsFileLocked(path)) return true;
        var opt = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = false, AttributesToSkip = FileAttributes.ReparsePoint };
        try
        {
            foreach (var f in Directory.EnumerateFiles(path, "*", opt))
                if (IsFileLocked(f)) return true;
        }
        catch (UnauthorizedAccessException) { return true; }
        catch (IOException) { return true; }
        return false;
    }

    // ---------- 휴지통으로 보내기 (IFileOperation) ----------

    const uint FOF_SILENT = 0x0004, FOF_NOCONFIRMATION = 0x0010, FOF_ALLOWUNDO = 0x0040, FOF_NOERRORUI = 0x0400,
               FOF_WANTNUKEWARNING = 0x4000, FOFX_RECYCLEONDELETE = 0x00080000;

    /// 쓱싹이 쓰는 조합. 휴지통으로만 보내고(RECYCLEONDELETE, ALLOWUNDO), 휴지통에 못 넣어 영구 삭제가 될 상황이면
    /// Windows 가 반드시 경고 창을 띄운다(WANTNUKEWARNING 은 NOCONFIRMATION 보다 앞선다).
    public const uint TrashFlags = FOF_SILENT | FOF_NOCONFIRMATION | FOF_ALLOWUNDO | FOF_NOERRORUI | FOF_WANTNUKEWARNING | FOFX_RECYCLEONDELETE;

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem
    {
        void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
        void GetParent(out IShellItem ppsi);
        void GetDisplayName(uint sigdnName, out IntPtr ppszName);
        void GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);
        void Compare(IShellItem psi, uint hint, out int piOrder);
    }

    [ComImport, Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileOperation
    {
        void Advise(IntPtr pfops, out uint pdwCookie);
        void Unadvise(uint dwCookie);
        void SetOperationFlags(uint dwOperationFlags);
        void SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string pszMessage);
        void SetProgressDialog(IntPtr popd);
        void SetProperties(IntPtr pproparray);
        void SetOwnerWindow(IntPtr hwndOwner);
        void ApplyPropertiesToItem(IShellItem psiItem);
        void ApplyPropertiesToItems(IntPtr punkItems);
        void RenameItem(IShellItem psiItem, [MarshalAs(UnmanagedType.LPWStr)] string pszNewName, IntPtr pfopsItem);
        void RenameItems(IntPtr pUnkItems, [MarshalAs(UnmanagedType.LPWStr)] string pszNewName);
        void MoveItem(IShellItem psiItem, IShellItem psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string? pszNewName, IntPtr pfopsItem);
        void MoveItems(IntPtr punkItems, IShellItem psiDestinationFolder);
        void CopyItem(IShellItem psiItem, IShellItem psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string? pszCopyName, IntPtr pfopsItem);
        void CopyItems(IntPtr punkItems, IShellItem psiDestinationFolder);
        void DeleteItem(IShellItem psiItem, IntPtr pfopsItem);
        void DeleteItems(IntPtr punkItems);
        void NewItem(IShellItem psiDestinationFolder, uint dwFileAttributes, [MarshalAs(UnmanagedType.LPWStr)] string pszName, [MarshalAs(UnmanagedType.LPWStr)] string? pszTemplateName, IntPtr pfopsItem);
        void PerformOperations();
        [return: MarshalAs(UnmanagedType.Bool)]
        bool GetAnyOperationsAborted();
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    static extern void SHCreateItemFromParsingName(string pszPath, IntPtr pbc, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, out IShellItem ppv);

    static readonly Guid CLSID_FileOperation = new("3ad05575-8857-4850-9277-11b85bdb8e09");

    /// 하나를 휴지통으로 보낸다. 절대 바로 지우지 않는다. 쉘 작업이라 STA 스레드에서 돈다.
    public static void RecycleWithShell(string path, IntPtr owner = default)
    {
        Exception? failure = null;
        var t = new Thread(() =>
        {
            try
            {
                var op = (IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(CLSID_FileOperation, true)!)!;
                try
                {
                    op.SetOperationFlags(TrashFlags);
                    if (owner != IntPtr.Zero) op.SetOwnerWindow(owner);
                    SHCreateItemFromParsingName(path, IntPtr.Zero, typeof(IShellItem).GUID, out var item);
                    op.DeleteItem(item, IntPtr.Zero);
                    op.PerformOperations();
                    if (op.GetAnyOperationsAborted()) throw new IOException("aborted");
                    Marshal.ReleaseComObject(item);
                }
                finally { Marshal.ReleaseComObject(op); }
            }
            catch (Exception e) { failure = e; }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.IsBackground = true;
        t.Start();
        t.Join();
        if (failure != null) throw failure;
    }

    // ---------- 디스크와 배터리 ----------

    public static Disk ReadDisk(string path)
    {
        try
        {
            var d = new DriveInfo(Path.GetPathRoot(path)!);
            return new(d.AvailableFreeSpace, d.TotalSize);
        }
        catch { return new(0, 0); }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SYSTEM_POWER_STATUS { public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag; public int BatteryLifeTime, BatteryFullLifeTime; }

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS s);

    /// 배터리 잔량과 충전 여부. 배터리가 없는 PC 는 (null, true).
    public static Power ReadPower()
    {
        if (!GetSystemPowerStatus(out var s) || s.BatteryFlag == 128 || s.BatteryFlag == 255 || s.BatteryLifePercent == 255) return new(null, true);
        return new(s.BatteryLifePercent, s.ACLineStatus == 1 || (s.BatteryFlag & 8) != 0);
    }

    // ---------- 낮은 우선순위 ----------

    [LibraryImport("kernel32.dll")]
    private static partial IntPtr GetCurrentThread();
    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetThreadPriority(IntPtr thread, int priority);

    /// 이 스레드의 CPU 와 디스크 우선순위를 낮춘다(THREAD_MODE_BACKGROUND_BEGIN). 예약 검사에서 쓴다.
    public static void BeginBackgroundMode() => SetThreadPriority(GetCurrentThread(), 0x00010000);
    public static void EndBackgroundMode() => SetThreadPriority(GetCurrentThread(), 0x00020000);
}

public static partial class Platform
{
    /// 그 이름의 프로세스 중 화면에 창을 가진 것이 있는지. 시작 부스트로 뒤에서만 도는 브라우저는 창이 없다.
    public static bool HasWindow(string processName)
    {
        var any = false;
        foreach (var p in System.Diagnostics.Process.GetProcessesByName(processName))
        {
            try { if (p.MainWindowHandle != IntPtr.Zero) any = true; } catch { }
            finally { p.Dispose(); }
        }
        return any;
    }
}
