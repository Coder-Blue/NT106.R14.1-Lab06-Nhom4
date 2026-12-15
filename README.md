# NT106.R14.1-Lab06-Nhom4

Bài thi thực hành Lab 06 môn NT106.R14.1 của nhóm 4 - Đề A: Kho hàng ngoại tuyến.

## Thành phần

- `Client/`: lõi đồng bộ C# (.NET 10) - cấu hình LAN, lưu trữ cục bộ an toàn,
  hàng chờ ngoại tuyến bền vững, TCP socket thô, heartbeat/reconnect, xử lý xung đột.
- `Forms/`, `Models/`, `Services/`, `Program.cs`: ứng dụng WinForms C# (.NET 10)
  với đăng nhập cấu hình LAN, bán hàng, nhập thêm hàng, xem tồn kho, đổi tên,
  hộp thoại xử lý xung đột và nhật ký đồng bộ.
- `Server/`, `Shared/`: máy chủ TCP đa luồng (C#/.NET 10) bind `0.0.0.0:9000`,
  SQLite thật (`Products`, `Transactions` với `tx_id` khóa chính, `ConflictLog`).
- `tests/`: kiểm thử xUnit cho client, giao diện WinForms, máy chủ và tích hợp
  thực server + hai client.

## Chạy nhanh

```powershell
# Máy chủ (máy trung tâm, mở firewall TCP 9000)
dotnet run --project Server -- 9000 inventory.db

# Máy khách (trên máy khác trong cùng LAN)
dotnet run --project NT106.R14.1-Lab06-Nhom4.csproj
```

Trong màn hình đăng nhập nhập IP LAN của máy chủ (ví dụ `192.168.1.100`),
cổng `9000`, mã chi nhánh duy nhất (`BRANCH_A`, `BRANCH_B`, ...). Không hardcode
`127.0.0.1`/`localhost`. Xem thêm `docs/server.md` và `docs/VERIFICATION.md`.

## Kiểm thử và định dạng

```powershell
dotnet test NT106.R14.1-Lab06-Nhom4.slnx
dotnet format NT106.R14.1-Lab06-Nhom4.slnx --verify-no-changes
```

Bảng phân công: `docs/TEAM_ASSIGNMENT.md`. Đặc tả giao thức: `GOAL.md`.
Đề bài: `TARGET.md`. Kiến trúc hiện tại: `CODEBASE.md`.
