# YMo Backend

Backend ASP.NET Core (.NET 8), sử dụng Entity Framework Core và PostgreSQL. Giữ tên thư mục hiện có là `YMo-BE`; namespace của mã nguồn là `YMo_BE`.

## Cấu trúc chính

```text
YMo-BE/
├── Controllers/
│   ├── Customers/          # API dành cho khách hàng
│   ├── Drivers/            # API dành cho tài xế
│   └── Admin/              # API dành cho quản trị viên
├── Entities/               # Các thực thể lưu trong cơ sở dữ liệu
├── DTOs/                   # Dữ liệu request và response của API
├── Data/
│   ├── AppDbContext.cs     # EF Core DbContext
│   └── Configurations/    # Cấu hình bảng, khóa, quan hệ và chỉ mục
├── Services/               # Xử lý nghiệp vụ
├── Interfaces/             # Hợp đồng của service và repository
├── Repositories/           # Truy cập dữ liệu qua AppDbContext
├── Hubs/                   # SignalR hubs cho cập nhật thời gian thực
├── Middlewares/            # Xử lý trong HTTP pipeline
├── Helpers/                # Các hàm hỗ trợ dùng chung
├── Enums/                  # Các tập giá trị và trạng thái
├── Migrations/             # Migration do EF Core sinh
├── Properties/             # Cấu hình chạy cục bộ có sẵn
├── Program.cs              # Đăng ký DI, middleware và endpoints
├── appsettings.json        # Cấu hình chung, không chứa bí mật
├── appsettings.Development.json
└── YMo-BE.csproj
```

Các thư mục rỗng có `.gitkeep` để được lưu trong Git. Các file mẫu WeatherForecast hiện có được giữ nguyên.

## Quy ước

- Luồng xử lý: `Controller → Service → Repository → AppDbContext`.
- Controller nhận/trả DTO; service xử lý nghiệp vụ; repository truy cập dữ liệu.
- Dùng PascalCase cho tên file và lớp, ví dụ `DriverService.cs`, `IDriverService.cs`, `DriverResponse.cs`.
- Namespace bám theo thư mục, ví dụ `YMo_BE.Controllers.Drivers`.
- Mỗi cấu hình entity triển khai `IEntityTypeConfiguration<TEntity>` trong `Data/Configurations`; `AppDbContext` tự nạp các cấu hình trong assembly.
- Khi bổ sung entity, thêm `DbSet<TEntity>` vào `AppDbContext` và sinh migration bằng EF Core.
- Dùng biến môi trường hoặc user secrets cho chuỗi kết nối và khóa bí mật.

## Phạm vi khởi tạo

Mục tiêu: có đủ thư mục theo cấu trúc yêu cầu, `AppDbContext` biên dịch được và giữ nguyên hành vi API hiện có.

Thứ tự thực hiện: tạo thư mục → thêm DbContext → kiểm tra build. Đây là khung tổ chức mã nguồn; chưa đăng ký DbContext vào DI, cấu hình kết nối PostgreSQL, tạo entity, migration hoặc API nghiệp vụ. Chỉ tạo các phần này khi triển khai tính năng tương ứng.

## Lệnh chạy

Chạy trong thư mục `YMo-BE`:

```bash
dotnet restore
dotnet build --no-restore
dotnet run
```
