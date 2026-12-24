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

Đã triển khai nghiệp vụ tài xế với đúng 5 bảng ứng dụng: `DriverAccounts`, `DriverProfiles`, `DriverVehicles`, `DriverDocuments`, `DriverSessions`. Bảng `__EFMigrationsHistory` phục vụ EF Core.

Có đăng ký/đăng nhập JWT riêng, hồ sơ nháp, gửi xét duyệt, admin duyệt từng giấy tờ, quản lý phiên nhận chuyến, heartbeat/SignalR và thống kê theo giờ Việt Nam. Phiên nhận chuyến duy trì cho đến khi tài xế chủ động tắt hoặc bị quản trị viên đình chỉ; mất heartbeat không tự chốt phiên. Điều phối vẫn yêu cầu GPS cập nhật. Xem [thay đổi thời hạn phiên](docs/handoffs/persistent-driver-availability.md), [tài liệu bàn giao](docs/handoffs/driver-domain.md) và [đặc tả](docs/specs/driver-domain.md).

## Lệnh chạy

Chạy trong thư mục `YMo-BE`:

Backend và EF CLI tự đọc `.env` trong thư mục hiện tại. File `.env` cục bộ đã được tạo với khóa Driver/Admin JWT ngẫu nhiên riêng; sửa `ConnectionStrings__DefaultConnection` cho đúng PostgreSQL, đặc biệt `Password=CHANGE_ME`. File này được bỏ qua bởi Git và không được copy vào build/publish.

Trên máy khác, copy `.env.example` thành `.env`, điền thông tin PostgreSQL và tạo hai khóa JWT ngẫu nhiên khác nhau, mỗi khóa tối thiểu 32 byte. Biến môi trường đã đặt trong terminal/server được ưu tiên hơn `.env`. Chỉ hỗ trợ `KEY=value` một dòng, có thể bọc giá trị bằng dấu nháy đơn/đôi; không nội suy biến hoặc dùng comment cuối dòng.

```powershell
dotnet restore
dotnet build --no-restore
dotnet ef database update
dotnet run
```

Không lưu khóa thật hoặc mật khẩu database vào repository. `appsettings.json` cố ý để trống các giá trị này. `dotnet ef` dùng `AppDbContextFactory` nên vẫn sinh migration/script khi chưa cấu hình khóa JWT.

## Chạy bằng Docker

Cần Docker Desktop chạy **Linux containers**, có Docker Compose V2. Trong thư mục `YMo-BE`:

```powershell
docker compose config --quiet
docker compose up --build -d
docker compose ps -a
docker compose logs -f api
```

- Swagger: http://localhost:8080/swagger (cấu hình Development mặc định).
- Kiểm tra API/database: http://localhost:8080/health.
- PostgreSQL trong Docker: `localhost:5433` khi dùng pgAdmin; database/user lấy từ `POSTGRES_DB`, `POSTGRES_USER` trong `.env`.
- App trên điện thoại dùng `http://<IP-LAN-may-chay-Docker>:8080` làm `EXPO_PUBLIC_API_URL`; backend cần được phép truy cập qua firewall của máy.

Compose có ba service: `db` → `migrate` → `api`. Database phải healthy, migration bundle chạy thành công rồi API mới khởi động. Service `migrate` kết thúc với mã 0 là bình thường. API image chạy bằng user thường, chỉ chứa bản publish và runtime .NET 8; `.env`, test, doc, example, source build/cache không vào runtime image. Dockerfile có target `migrations` riêng cho EF bundle.

File `.env` hiện tại đã được bổ sung các biến Docker còn thiếu; mật khẩu database Docker được tạo ngẫu nhiên riêng. Giữ nguyên các khóa JWT đang có:

```dotenv
POSTGRES_DB=ymo_driver
POSTGRES_USER=ymo_driver
POSTGRES_PASSWORD=<mat-khau-ngau-nhien-rieng-cho-docker>
POSTGRES_PORT=5433
API_PORT=8080
```

`ConnectionStrings__DefaultConnection` dành cho chạy native được giữ nguyên. Compose tự tạo kết nối tới **Host=db;Port=5432** trong mạng container; không dùng localhost của container và không cập nhật database PostgreSQL native ở cổng 5432. Dữ liệu mới của Docker nằm trong named volume riêng.

Cập nhật code/migration và khởi động lại:

```powershell
docker compose up --build -d
docker compose logs migrate
```

Nếu cần chủ động chạy lại migration trên database Docker đang chạy:

```powershell
docker compose run --rm migrate
```

Dừng stack, giữ dữ liệu database:

```powershell
docker compose down
```

Không thêm `--volumes` nếu muốn giữ dữ liệu. `POSTGRES_PASSWORD` chỉ khởi tạo mật khẩu khi volume mới; sửa biến này sau đó không tự đổi mật khẩu database đã tồn tại. Chạy `docker compose config --quiet` để kiểm tra cấu hình mà không in secret ra terminal.

Docker Compose này phục vụ phát triển cục bộ, mặc định HTTP. Khi triển khai công khai cần cấu hình HTTPS/reverse proxy, environment Production và khóa/secret phù hợp. Các adapter face/Trips vẫn giữ nguyên trạng thái cần tích hợp như mô tả bên dưới.

## URL và port được phép gọi API

Danh sách **origin của web Driver** được cấu hình trong `.env`, mỗi URL một dòng đánh số:

```dotenv
Cors__AllowedOrigins__1=http://localhost:8081
Cors__AllowedOrigins__2=http://localhost:8082
Cors__AllowedOrigins__3=http://127.0.0.1:8081
Cors__AllowedOrigins__4=http://127.0.0.1:8082
```

Origin phải có dạng `http(s)://host[:port]`, không thêm `/api`, đường dẫn, query hoặc `*`. Ví dụ `http://localhost:8081` khác `http://localhost:9999`, khác `http://127.0.0.1:8081` và khác `https://localhost:8081`. Thêm URL thật của web Driver/LAN/domain triển khai vào danh sách khi cần. Đây không phải port lắng nghe của backend; API Docker vẫn ở port 8080.

Backend trả `403 ORIGIN_NOT_ALLOWED` cho request `/api` hoặc `/hubs` có Origin ngoài danh sách, kể cả preflight và WebSocket handshake. Origin hợp lệ được phép preflight/CORS nhưng các API bảo vệ vẫn cần JWT. Swagger cùng origin với API hoạt động bình thường. Nếu không cấu hình danh sách, mọi origin web khác backend đều không được phép.

CORS là cơ chế trình duyệt, không xác thực danh tính app. React Native native/Postman/curl có thể không gửi hoặc tự đặt Origin nên vẫn phải được kiểm soát bằng JWT, role và quyền dữ liệu. Không nhúng khóa JWT bí mật vào app Driver. Browser SignalR dùng bearer và `withCredentials:false`; backend không bật CORS cookie credentials.

Sau khi sửa `.env`, khởi động lại backend; với Docker chạy lại `docker compose up --build -d` để áp dụng biến môi trường.

## Kiểm thử

Kiểm thử tích hợp cần PostgreSQL thử nghiệm với tài khoản có quyền tạo database. Mỗi fixture tạo database tên ngẫu nhiên `ymo_driver_test_<guid>` rồi chỉ xóa chính database đó. Database được chỉ định trong chuỗi kết nối quản trị không bị xóa.

```powershell
$env:YMO_TEST_POSTGRES = 'Host=localhost;Port=5432;Database=postgres;Username=<tai-khoan-test>;Password=<mat-khau-test>'
dotnet test tests/YMo.Driver.Tests/YMo.Driver.Tests.csproj
dotnet ef migrations has-pending-model-changes
dotnet ef migrations script --idempotent --output docs/driver-domain.sql
```

Nếu không đặt `YMO_TEST_POSTGRES`, bộ test kết nối instance cục bộ riêng tại `127.0.0.1:55432`, user `ymo_test`. Chỉ chạy kiểm thử policy không cần PostgreSQL: `dotnet test tests/YMo.Driver.Tests/YMo.Driver.Tests.csproj --filter FullyQualifiedName~DriverPolicyTests`.

Trên máy hiện tại đã khởi tạo cluster thử nghiệm trong `.local/postgres` (không lưu Git). Có thể bật/tắt riêng cluster này bằng PostgreSQL 18:

```powershell
& 'C:\Program Files\PostgreSQL\18\bin\pg_ctl.exe' -D .local/postgres -l .local/postgres-server.log -o '-h 127.0.0.1 -p 55432' -w start
dotnet test tests/YMo.Driver.Tests/YMo.Driver.Tests.csproj
& 'C:\Program Files\PostgreSQL\18\bin\pg_ctl.exe' -D .local/postgres -m fast -w stop
```

## Các tích hợp cần cung cấp

- `IDriverFaceVerifier`: đã có provider SelfHosted chạy OpenCV/SFace/MiniFASNet nội bộ, không gọi API nhận diện bên ngoài. Xem [cách chạy dịch vụ và giới hạn](FaceVerification/README.md). Provider mặc định Unavailable trả `503 FACE_PROVIDER_UNAVAILABLE`; không tự xác minh thành công khi thiếu service/model.
- `IDriverTripGateway`: đọc chuyến theo `DriverSessionId` và thống kê theo thời điểm hoàn thành. Khi chưa có Trips, tắt nhận chuyến vẫn có hiệu lực nhưng phiên giữ `Closing`, `summaryIsFinal=false` và `pendingReason=TRIP_INTEGRATION_UNAVAILABLE`.
- Storage riêng tư: các trường ảnh giấy tờ nhận key `drivers/{driverId}/...`. Upload qua `POST /api/driver/files`, đọc qua `GET /api/driver/files?key=...`, đều cần JWT. Chọn provider Local (ngoài `wwwroot`, cần volume) hoặc Cloudinary (authenticated, dùng chung giữa các instance); phản hồi không cache.
- Bộ nhớ tạm mặc định dùng cho **một instance**. Cần thay hai interface lưu proof/heartbeat bằng shared cache có thao tác atomic trước khi chạy nhiều replica.

## Tài xế demo (Development / Testing)

Chạy từ thư mục `YMo-BE` sau khi đã cập nhật migrations:

```powershell
dotnet run --no-launch-profile -- --seed-driver-demo
```

Tài khoản `driver@gmail.com`, mật khẩu `12345678` được băm BCrypt theo hệ thống. Seeder chỉ chạy khi gọi CLI, từ chối Production, không thay đổi schema và không tự chạy lúc API khởi động. Chạy lại không tạo trùng; giữ lịch sử đăng nhập và thời điểm tạo, từ chối ghi đè tài khoản ngoài bộ demo hoặc tài xế còn phiên chưa kết thúc.

Dữ liệu gồm hồ sơ Active/Offline, xe Honda xanh đã duyệt, 6 ảnh giấy tờ DEMO, hợp đồng PDF và nguồn ảnh chân dung. Không tạo DriverSessions, không bỏ qua xác minh khuôn mặt. Lần tạo mới LastLoginAt/LastLoginDevice là null; đăng nhập thử sẽ cập nhật audit theo nghiệp vụ hiện tại. JSONB lưu private storage key, không lưu Base64 hoặc URL ảnh Internet.

Mỗi tài xế có tối đa một xe và một dòng `DriverDocuments`, chứa toàn bộ giấy tờ cá nhân và xe, liên kết bằng `DriverId` duy nhất. `DriverDocuments` và `DriverSessions` không còn cột `VehicleId`; `DriverVehicles` không còn cột `Images`. Thông tin xe trong phản hồi phiên được lấy theo xe hiện tại của tài xế, không phải xe lưu riêng theo lịch sử từng phiên; nếu tài xế không còn xe, trường `vehicle` trả null. Khi triển khai cần cập nhật API cùng các migration mới. Migration gộp hai dòng giấy tờ cũ trước khi bỏ cột, giữ đủ nội dung JSONB, thời điểm tạo sớm nhất và cập nhật mới nhất.

Khi dùng provider `Local`, `FileStorage__RootPath` mặc định `.local/private-files`, phải nằm ngoài `wwwroot`. Docker dùng named volume `private-files` tại `/app/storage/private`. Có thể seed image Docker đã build bằng:

```powershell
docker compose up --build -d
docker compose run --rm --no-deps api --seed-driver-demo
```

Với provider Local, không xóa volume khi cần giữ file; Render cần persistent disk riêng tư và cấu hình FileStorage__RootPath. Với Cloudinary, triển khai BE mới và cấu hình đủ biến môi trường Cloudinary như hướng dẫn bên dưới; ảnh không phụ thuộc ổ đĩa của Render. Seeder chạy trong Development/Testing và lưu file qua provider đang chọn. Chi tiết giấy phép ảnh nằm trong `SeedAssets/DriverDemo/credits.json` và phần nguồn ảnh trên màn Tài khoản.

## Lưu ảnh và giấy tờ bằng Cloudinary

Cấu hình **chỉ ở Backend** (`.env` khi chạy local, Environment Variables khi chạy Render):

```dotenv
FileStorage__Provider=Cloudinary
Cloudinary__CloudName=<cloud-name>
Cloudinary__ApiKey=<api-key>
Cloudinary__ApiSecret=<api-secret>
```

Lấy thông tin trong Cloudinary Console → API Keys. Không có cấu hình `Folder`: file nằm ở thư mục gốc, public ID được tạo ổn định từ storage key và có gắn mã tài xế để không trùng tên. Không đưa ApiSecret hoặc CLOUDINARY_URL chứa secret vào ứng dụng Driver.

Tệp được tải lên qua SDK Cloudinary chính thức, dạng `raw` và delivery type `authenticated`, giữ nguyên byte ảnh/PDF/SVG. Không xử lý/cắt ảnh giấy tờ. Database vẫn lưu key `drivers/{driverId}/...`; app tiếp tục đọc qua API có JWT, không lưu Cloudinary URL vào JSONB. Backend tải lại qua URL ký có hạn 60 giây rồi trả nội dung với `no-store`; không trả URL này cho app. Không tự chuyển sang Local khi Cloudinary lỗi. Khi dùng Cloudinary, ảnh mới không phụ thuộc ổ đĩa tạm của Render.

Chuyển các file **đang được tham chiếu trong Database** từ máy hiện tại lên Cloudinary trước khi đổi provider:

```powershell
# Đã điền 3 khóa Cloudinary; vẫn có thể giữ Provider=Local trong bước này.
dotnet run --no-launch-profile -- --migrate-driver-files-to-cloudinary
# Sau khi chuyển thành công: đặt FileStorage__Provider=Cloudinary và khởi động lại BE.
```

Lệnh kiểm tra đủ file nguồn trước khi upload, đối chiếu nội dung tải lại từng file, giữ nguyên bản local và không sửa key Database. Chạy lại dùng cùng public ID; không tạo asset trùng. Nếu chuyển dở do mạng, sửa nguyên nhân và chạy lại; chỉ bật Cloudinary sau khi lệnh hoàn tất. File orphan/ảnh xe cũ không còn được DB tham chiếu sẽ không được chuyển. Với Docker cần dùng đúng nguồn local đã có file; CLI không tự lấy file từ máy khác.

API upload mới: `POST /api/driver/files`, header `Authorization: Bearer <token>`, body `multipart/form-data` có trường `file`. Chấp nhận JPEG, PNG, WebP, PDF tối đa 10 MiB; kiểm tra nội dung đầu file, giới hạn 10 lượt/phút/tài xế. Trả `201` với `{ "key": "drivers/.../uploads/...", "contentType": "image/png", "size": 12345 }`. Sau đó gửi key tới API cập nhật avatar/giấy tờ hiện có. Upload không tự sửa giấy tờ đã duyệt và không nhận storage key/URL do client chỉ định. File SVG/JSON chỉ phục vụ dữ liệu demo nội bộ, không nhận qua API upload.

API đọc: `GET /api/driver/files?key=<key>` có JWT của chính tài xế. Request không đăng nhập trả 401, tài xế khác trả 403, file không có trả 404, lỗi upstream trả mã an toàn `FILE_STORAGE_UNAVAILABLE` (503). Có thể cần bật quyền phân phối PDF trong phần Security của Cloudinary tùy chính sách tài khoản. Cấu hình Docker Compose đã chuyển tiếp đủ các biến Cloudinary; trên Render phải thêm các biến này và triển khai phiên bản Backend mới.
