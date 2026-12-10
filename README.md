# ToolAutoWeb — Multi-session Automation Lab

Lab app (.NET 8 + Avalonia UI + Playwright) để luyện kỹ thuật automation desktop:
quản lý nhiều "session đăng nhập" độc lập, mỗi session tự động login + chạy vòng lặp
tác vụ, có thể pause/resume/stop, trạng thái hiển thị real-time trên UI.

**Chỉ dùng trên web app bạn kiểm soát** (vd. `ToolAutoWeb.TestSite` đi kèm) hoặc site
cho phép automation — không nhắm vào dịch vụ bên thứ ba có ToS cấm.

## Kiến trúc

```
src/
  ToolAutoWeb.Core/            domain model + interfaces, KHÔNG phụ thuộc Playwright
    Models/                    SessionConfig, SessionState, SessionStatus, LoginSelectors,
                                TaskRunnerOptions, AutomationOptions
    Abstractions/               IStorageStateStore, ITaskRunner, ITaskRunnerFactory, ISessionScheduler
    Concurrency/                PauseTokenSource (pause/resume cooperative, không polling)

  ToolAutoWeb.Infrastructure/  config, logging, storage state persistence
    Configuration/              ConfigurationFactory
    Logging/                   SerilogConfigurator
    Storage/                   FileStorageStateStore (+ StorageStateEncryptor AES-GCM tùy chọn)

  ToolAutoWeb.Automation/      Playwright wrapper — nơi login/scrape/click thật diễn ra
    BrowserManager              1 Browser process dùng chung
    ContextFactory               N BrowserContext độc lập (cookie/localStorage riêng) + load/save StorageState
    LoginFlow                    điền form, submit, chờ điều kiện, lưu StorageState
    TaskRunner                   vòng lặp async, pause/resume, retry + exponential backoff
    TaskRunnerFactory / SessionScheduler   quản lý nhiều TaskRunner cùng lúc

  ToolAutoWeb.App/             Avalonia UI (MVVM, CommunityToolkit.Mvvm) + DI composition root
    Program.cs                  ServiceCollection, Serilog, appsettings.json, sessions.json
    ViewModels/                 MainViewModel (ObservableCollection<SessionViewModel>), SessionViewModel
    Views/MainWindow.axaml       danh sách session + Start/Pause/Resume/Stop + nhật ký hoạt động

  ToolAutoWeb.TestSite/         web app test tối thiểu (cookie-based login) để lab tự chạy
  ToolAutoWeb.Tests/            xUnit: LoginFlow + TaskRunner, chạy với browser thật + TestSite thật
```

Nguyên tắc tách layer: **App không bao giờ reference trực tiếp Playwright** — ViewModel
chỉ nói chuyện với `ISessionScheduler` (Core). Chỉ `Program.cs` (composition root) biết
tới các type cụ thể trong `Automation`.

## Vì sao Playwright (không phải Selenium/PuppeteerSharp)

| | Selenium | PuppeteerSharp | Playwright |
|---|---|---|---|
| Cô lập nhiều session | Phải mở nhiều browser process riêng (tốn tài nguyên) | Có BrowserContext nhưng tự quản cookie/localStorage thủ công | `BrowserContext` rẻ, độc lập — 1 Browser, N context |
| Lưu/khôi phục đăng nhập | Không có API chuẩn | Không có API chuẩn | `StorageState` — đúng API cho đúng nhu cầu |
| Async | Có nhưng gốc sync | Async-native | Async-native, Microsoft maintain |

→ `BrowserContext` + `StorageState` là lý do quyết định, khớp thẳng với yêu cầu
"nhiều session độc lập, không login lại mỗi lần".

## Chạy

```bash
dotnet build

# 1) web app test (cookie-based, user: demo1/pass1, demo2/pass2)
dotnet run --project src/ToolAutoWeb.TestSite -- 5178

# 2) cài Chromium cho Playwright (1 lần)
node src/ToolAutoWeb.App/bin/Debug/net8.0/.playwright/package/cli.js install chromium

# 3) chạy app (sessions.json trỏ sẵn vào TestSite ở bước 1)
dotnet run --project src/ToolAutoWeb.App
```

Trong UI: **Start tất cả** (hoặc Start từng session) → mỗi session tự login vào
`ToolAutoWeb.TestSite`, lưu `storage-states/{id}.json`, rồi lặp mở `TargetUrl` theo
`IntervalSeconds` cấu hình trong `sessions.json`. **Pause/Resume/Stop** hoạt động theo
từng session, không chặn UI thread (status cập nhật qua `IProgress<SessionState>` →
`Dispatcher.UIThread.Post`).

## Cấu hình

- `src/ToolAutoWeb.App/appsettings.json` — `Automation` (Headless, SlowMoMs,
  StorageStateDirectory, EncryptStorageState), `TaskRunner` (MaxRetries, BaseBackoff,
  MaxBackoff), `Serilog`.
- `src/ToolAutoWeb.App/sessions.json` — danh sách session: `LoginUrl`, `TargetUrl`,
  `Username`/`Password`, `Selectors` (CSS selector cho form login + điểm nhận biết đã
  đăng nhập), `IntervalSeconds`.
- `EncryptStorageState: true` → StorageState mã hóa AES-GCM tại chỗ, key tại
  `storage-states/.key` hoặc biến môi trường `TOOLAUTOWEB_SSKEY` (base64, 32 byte).
  Đủ dùng cho lab local — production nên dùng DPAPI/KMS thay vì key-on-disk.

## Test

```bash
dotnet test src/ToolAutoWeb.Tests
```

`ToolAutoWeb.Tests` tự khởi `TestSiteServer` + 1 Chromium headless dùng chung
(`TestSiteFixture`), mỗi test có `BrowserContext` riêng. Bao gồm:

- `LoginFlowTests`: login mới lưu StorageState; lần chạy sau tái sử dụng StorageState
  và **không** vào lại trang login; dùng **Playwright route mocking**
  (`page.RouteAsync`) để giả lập form login lỗi, xác nhận LoginFlow báo lỗi đúng cách
  thay vì "âm thầm thành công".
- `TaskRunnerTests`: pause chặn vòng lặp (cooperative, không polling CPU) rồi resume
  tiếp tục; dùng route mocking để mô phỏng trang đích "sập" giữa chừng → xác nhận
  retry + exponential backoff rồi chuyển `Faulted` đúng sau khi vượt `MaxRetries`.

## Mở rộng lên hàng chục session

`SessionScheduler` là `ConcurrentDictionary`-based, mỗi `TaskRunner` độc lập trên
`Task` riêng; thêm session chỉ cần thêm entry vào `sessions.json` — không đổi code.
Giới hạn thực tế là tài nguyên Chromium (mỗi `BrowserContext` nhẹ hơn nhiều so với mở
cả trình duyệt, nhưng vẫn tốn RAM theo số tab/trang đang mở).
