// 설정과 기록. %APPDATA%\Sseuksak\settings.json 에 둔다.
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sseuksak.Core;

public sealed class AppSettings
{
    public Every Every { get; set; } = Every.Weekly;
    /// 1 = 일요일 … 7 = 토요일
    public int Weekday { get; set; } = 1;
    public int Hour { get; set; } = 22;
    public int Minute { get; set; } = 0;
    public int ThresholdGB { get; set; } = 5;
    public List<string> Exclusions { get; set; } = [];
    public LangChoice Language { get; set; } = LangChoice.Auto;

    public DateTime? FirstRun { get; set; }
    public DateTime? LastClean { get; set; }
    public DateTime? LastScan { get; set; }
    public DateTime? NextScan { get; set; }
    public string? ScheduleSig { get; set; }
    /// 지금까지 쓱싹으로 휴지통에 옮긴 크기
    public long ReclaimedTotal { get; set; }
    /// 지난번 검사의 합계. 이번 실행에서 아직 검사하지 않았을 때 보여 준다.
    public long LastTotal { get; set; }
    public long LastJunk { get; set; }

    [JsonIgnore] public Schedule Schedule => new(Every, Weekday, Hour, Minute);
    [JsonIgnore] public long Threshold => ThresholdGB * 1_000_000_000L;
}

public sealed class SettingsStore(string path)
{
    public string Path { get; } = path;

    public static string DefaultPath =>
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Sseuksak", "settings.json");

    static readonly JsonSerializerOptions Opt = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(Path)) return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(Path), Opt) ?? new();
        }
        catch { }
        return new();
    }

    /// 쓰다가 꺼져도 망가지지 않게 옆에 쓰고 바꿔 끼운다.
    public void Save(AppSettings s)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        var tmp = Path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(s, Opt));
        File.Move(tmp, Path, true);
    }
}
