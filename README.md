# Umi Achievement Claimer

**Windows x64 · Bản xem thử 1.13.0 · Vietnamese / English**

[Tiếng Việt](#tiếng-việt) · [English](#english) · [Build and tests](#build-and-tests) · [Release notes](docs/CHANGELOG.md) · [Stable download](https://github.com/TDUmii/UmiAchievementClaimer/releases/latest)

## Tiếng Việt

Umi mở thẳng thư viện Steam trên máy. Chọn ảnh bìa để xem thành tựu của game. Ứng dụng chỉ thay đổi những mục bạn đánh dấu và xác nhận trong cửa sổ riêng.

### Dùng nhanh

1. Mở Steam và đăng nhập. Chạy `UmiAchievementClaimer.exe` trong thư mục đã giải nén.
2. Gõ tên game hoặc AppID. Bạn có thể gõ tiếng Việt không dấu. Bấm ngôi sao để ghim game, hoặc đổi sang dạng danh sách để xem AppID. Nếu thiếu game, bấm **Chọn thư mục** rồi chọn thư mục cài đặt.
3. Chọn game và chờ quét. Kiểm tra tên game, AppID và tiến độ. Nút **ⓘ** cạnh **Quét lại** mở đường dẫn, thông tin kỹ thuật và **Kiểm tra**.
4. Lọc **Chưa mở** và đánh dấu từng mục. **Chọn nhanh** chỉ chọn các mục chưa mở trong kết quả đang hiển thị. Mục đã chọn vẫn được giữ khi bạn tìm hoặc lọc. Dùng **Đã chọn** để xem lại toàn bộ.
5. Đóng game trước khi thay đổi hồ sơ. Bấm **Xem lại và mở**, kiểm tra tên game, AppID, tên thành tựu và mã API. Chọn **Hủy** nếu có mục không đúng. Việc mở thành tựu có thể không hoàn tác được.
6. Khi cần đối chiếu, mở **Nhật ký** hoặc chọn **Thống kê → Quét lại** cho game đang mở. Quét lại chỉ đọc trạng thái. Umi không tự gửi lại yêu cầu mở thành tựu.

### Phím tắt

| Phím | Thao tác |
| --- | --- |
| Ctrl+F | Tìm game hoặc thành tựu trên màn hình hiện tại |
| Ctrl+L | Trở về thư viện và tìm game khác |
| F5 | Làm mới thư viện hoặc quét lại game đang mở |
| Mũi tên, Home, End | Di chuyển giữa các game |
| F | Thêm hoặc bỏ yêu thích cho game đang được trỏ bằng bàn phím |
| Space | Đánh dấu hoặc bỏ chọn thành tựu chưa mở |
| Enter | Mở game khi tìm được đúng một kết quả, hoặc xem chi tiết dòng thành tựu |
| Esc | Xóa tìm kiếm, bỏ bộ lọc hoặc quay lại. Trong cửa sổ xác nhận, Esc hủy thao tác |

### Cài đặt và cập nhật

- Bản xem thử mặc định dùng **tiếng Việt** nếu chưa lưu lựa chọn. Nút **EN / VI** đổi ngôn ngữ ngay. Ứng dụng ghi nhớ ngôn ngữ, kiểu hiển thị thư viện và màu giao diện.
- **Cài đặt** có ba bảng màu, màu nhấn riêng và nút **Kiểm tra cập nhật**. Umi kiểm tra GitHub sau khi mở. Chỉ bản phát hành mới hơn có đủ tệp EXE và SHA-256 mới hiện nút cài đặt. Umi kiểm tra tệp tải về rồi hỏi trước khi đóng và thay ứng dụng.
- **Thống kê** lưu tối đa 30 trạng thái khác nhau mỗi AppID. Chọn game trong lịch sử để xem từng lần quét hoặc xuất bản lưu gần nhất ra CSV.
- Cấu hình, mục yêu thích và lịch sử nằm trong `%APPDATA%\UmiAchievementClaimer`. Bản xem thử và bản ổn định dùng chung thư mục này. Lịch sử được phân theo hồ sơ Windows và AppID. Hãy cân nhắc điều này khi dùng nhiều tài khoản Steam trên cùng một hồ sơ Windows.

## English

This portable native Windows app opens on your installed Steam library. Search by game or AppID, star a favorite, switch between covers and a compact list, or use **Browse folder**. Choose a game to start a read-only scan. Use **EN** to switch from the Vietnamese first-run default.

- **Review** the game, AppID and progress. Open the information button for the folder, Steam preflight and technical details. Artwork and global unlock rates are optional public data.
- **Search** by title, description or API ID. Use All, Locked, Unlocked or Selected. Sort by original order, name, state or global rarity. Unknown percentages stay last. Press Enter on a row for full details and Copy API ID.
- **Select** locked achievements with the checkbox column or Space. Quick select acts on visible matches. Clear all also removes hidden selections. Selected reveals checks hidden by filters. Returning to the library keeps the pending selection until you switch games or rescan.
- **Confirm** only after closing the game and reviewing each selected achievement. Cancel has initial focus. The app never submits an automatic claim or retries a write after interruption.
- **Inspect** local history, review a pending result, rescan the open game or export the selected game's latest snapshot as CSV. Successful scans are deduplicated and limited to 30 states per AppID and Windows profile. Steam accounts sharing that Windows profile share the same local history.
- **Update** from Settings, Insights or the update badge. The updater uses the project's GitHub release and published SHA-256 digest, then asks before replacing the portable EXE. The preview uses the same settings and local data directory as the stable app.

Use only with games and accounts you are authorized to access. Changes may be irreversible. Compatibility depends on the game, Steam session and server-side restrictions. A successful local API readback does not independently establish server synchronization. Failed scans and games with zero achievements have separate states.

## Build and tests

Windows 10/11 x64, the .NET Framework 4.x C# compilers and PowerShell are required. The build embeds x86 and x64 workers and needs no NuGet restore.

```powershell
.\build.ps1 -Preview
.\tests\run-ui.ps1 -Preview -SkipBuild
.\tests\run-artwork.ps1 -Preview -SkipBuild
.\tools\package-release.ps1 -Preview -SkipBuild -SkipTests
```

The preview EXE, portable ZIP and hashes go under `build\preview`. The UI suite uses synthetic data in an isolated profile. The separate artwork check uses public Steam endpoints and requires a network connection. Neither test submits a claim.

Without `-Preview`, the build targets `dist\UmiAchievementClaimer.exe`. Normal packaging removes older generated portable ZIPs in `dist` after creating the new one. Preview packaging leaves that folder untouched.

[Preview QA](docs/QA_V1_13_0_UI.md) · [Architecture](docs/ARCHITECTURE.md) · [Design](DESIGN.md) · [Product](PRODUCT.md) · [GitHub Actions](https://github.com/TDUmii/UmiAchievementClaimer/actions)

This repository currently has no license file. Public access alone does not grant reuse rights.
