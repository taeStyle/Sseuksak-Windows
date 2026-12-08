# 쓱싹 for Windows

맥용 [쓱싹](https://github.com/taeStyle/Sseuksak)의 Windows 11 버전.

**소개 페이지:** [itchworks.net/sseuksak](https://itchworks.net/sseuksak) · **내려받기:** [Releases](https://github.com/taeStyle/Sseuksak-Windows/releases/latest)
작업 표시줄 알림 영역에 머물면서 정해진 때에 조용히 검사하고, 청소할 때가 되면 아이콘에 주황 점을 띄운다.
지우는 것은 없고 모두 **휴지통으로** 옮긴다.

인수인계 문서: [HANDOFF.md](HANDOFF.md)

## 지금 되는 것 (1·2단계)

- 트레이 아이콘과 메뉴(정리할 수 있는 용량, 디스크 막대, 지금 청소하기, 마지막·다음 검사), 청소할 때 주황 점
- 예약 검사(매일 / 매주 요일 / 매달 1일, 기본 매주 일요일 밤 10:00). 낮은 우선순위로 돌고, 배터리 20% 아래면 한 시간씩 미룬다
- 찾는 것
  - 시스템 찌꺼기: `%TEMP%`의 하루 넘은 것, `CrashDumps`, WER 오류 보고서, Chrome·Edge·Firefox 캐시, 휴지통 크기(세기만)
  - 개발 도구: npm, pip, Yarn, NuGet, Gradle 캐시 (있는 것만)
  - 설치 파일: 다운로드 폴더 바로 아래의 `.exe` `.msi` `.msix` `.msixbundle` (2주 넘은 것만 미리 고름)
  - 아이폰 백업: Apple 기기 앱·iTunes(두 위치 모두). 미리 고르지 않음
- 청소 창: 요약(선택한 용량 링, 분류 카드), 분류별 목록(보기, 제외), 옮기기 전 확인, 결과와 건너뛴 이유
- 청소할 때 판단(맥 `dueReasons`와 같음). 단, 휴지통 크기는 판단에서 뺀다. 쓱싹이 옮긴 것이 휴지통에 쌓여서, 세면 청소한 뒤에도 주황 점이 남기 때문이다(화면의 합계에는 보인다)
- 지금까지 확보한 용량 누적
- 설정: 검사 주기와 시각, 알림 기준, Windows 시작 시 열기(HKCU Run), 언어(Windows 따라가기/한국어/영어), 제외 목록
- 설정 파일: `%APPDATA%\Sseuksak\settings.json`

- 직접 골라요(미리 고르지 않음)
  - 오래된 큰 파일: 사용자 폴더의 200MB 넘고 1년 넘게 안 연 파일. `AppData`, 숨은 폴더, `node_modules` 같은 도구 폴더, 클라우드 자리표시 파일은 뺀다
  - 중복 파일: 1MB 넘는 같은 내용 파일(크기 → 앞부분 해시 → 전체 해시). 먼저 만든 것을 원본으로 남기고, 묶음마다 하나는 꼭 남긴다
  - 앱 지우기: 레지스트리 `Uninstall` 키(HKCU, HKLM)로 목록을 만든다. 시스템 구성 요소·업데이트·공용 런타임(Visual C++, .NET)은 뺀다. 마지막 사용은 UserAssist 기록과 설치 폴더 exe 를 본다(모르면 설치한 날). 180일 넘게 안 쓴 앱을 먼저 보인다
    - 앱의 제거 프로그램을 실행하고(UAC 는 사용자가 직접 누른다), Uninstall 키가 사라진 것을 확인한 앱만 남은 폴더를 휴지통으로 옮긴다
    - 남은 폴더는 `AppDataRoaming·Local·LocalLow` 아래 `{앱 이름}` 또는 `{회사}{앱 이름}` 만. Microsoft, Packages, Temp 같은 흔한 이름과 다른 앱도 쓰는 이름은 뺀다
    - Microsoft Store 앱은 아직 다루지 않는다
- 용량 지도: 사용자 폴더를 훑어 크기 비율 사각형으로 보인다(맥 `squarify`). 폴더를 누르면 안으로 들어간다. 보기만 한다

## 안전 규칙

- 영구 삭제는 하지 않는다. `IFileOperation`에 `FOFX_RECYCLEONDELETE | FOF_ALLOWUNDO | FOF_WANTNUKEWARNING`을 켜서 휴지통으로만 보낸다.
- 옮기기 전에 확인한다(`Cleaner.Check`): 내부 고정 드라이브인지(USB·SD·네트워크 거절), 그 드라이브 휴지통이 켜져 있는지, 휴지통 한도보다 작은지("휴지통에 들어가지 않아 건너뜀"), 정션·심볼릭 링크를 거치지 않는지, 잠긴 파일이 없는지, 브라우저가 꺼져 있는지.
- 마지막 관문은 `Safety.IsSafeToTrash` 하나다. 사용자 폴더 안의 정해진 곳만 받고 `C:\Windows`, `Program Files`, `ProgramData` 등은 거절한다.
- 관리자 권한을 요청하지 않는다(`asInvoker`). Windows 업데이트 찌꺼기는 저장소 센스로 안내만 한다.
- 네트워크 기능 없음.

## 구조

```
src/Sseuksak.Core   화면 없는 계산: 찾기(Scanner), 안전(Safety), 옮기기(Cleaner), 일정·판단(Schedule), Windows 호출(Platform)
src/Sseuksak.App    WPF 트레이 앱(Tray, MenuPopup, CleanWindow, SettingsWindow)
tests/Sseuksak.Tests xUnit. 모두 임시 폴더와 가짜 휴지통으로 시험한다
ref/                맥 버전 참고 자료
```

## 빌드와 시험

.NET 10 SDK가 필요하다(`global.json`).

```powershell
dotnet test
```

진짜 휴지통 시험(임시 폴더의 시험 파일 하나를 휴지통에 보냈다가 다시 꺼낸다):

```powershell
$env:REAL_TRASH = "1"; dotnet test; Remove-Item Env:REAL_TRASH
```

화면을 PNG로 저장해 보기(검사만 하고 아무것도 옮기지 않는다):

```powershell
dotnet run --project src/Sseuksak.App -- --snapshot .\shots
```

## exe 하나로 만들기

```powershell
dotnet publish src/Sseuksak.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
```

`publish\Sseuksak.exe` 하나가 나온다(약 75MB, .NET 런타임 포함).

### 처음 실행할 때

- 서명하지 않은 exe라서 Windows SmartScreen이 막을 수 있다. **추가 정보 → 실행**을 눌러야 한다.
- Windows 11은 새 트레이 아이콘을 숨긴다. 작업 표시줄의 **^** 안에 있다. 늘 보이게 하려면 **설정 → 개인 설정 → 작업 표시줄 → 기타 시스템 트레이 아이콘**에서 쓱싹을 켠다.
- 실행 인자 `--background`는 창 없이 트레이에만 뜬다(Windows 시작 시 실행이 쓴다).

## 라이선스

[MIT](LICENSE)
