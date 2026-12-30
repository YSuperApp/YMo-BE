# Xác minh khuôn mặt tự host

Không gọi dịch vụ nhận diện bên ngoài. FastAPI/OpenCV chạy nội bộ; video chỉ xử lý tạm, không tải lên Cloudinary, không lưu embedding vào Database. Ảnh tham chiếu là ảnh chân dung riêng tư của hồ sơ đã được duyệt, lấy qua storage hiện có (Cloudinary/Local). Cloudinary vẫn lưu ảnh hồ sơ theo cấu hình trước đó, không thực hiện nhận diện.

Luồng: camera trước quay im lặng 6 giây → Backend kiểm tra JWT/challenge và nạp ảnh tham chiếu → service đối chiếu SFace, kiểm tra một mặt/độ nét/ánh sáng, MiniFASNet PAD và động tác đưa gần/xa rồi trở về → Backend cấp khóa một lần → tạo phiên Online. Đổi ảnh tham chiếu/xe, hết hạn hoặc dùng lại khóa đều bị từ chối. Service giữ dấu vết hash video 10 phút để chặn gửi lại cùng clip; không lưu ảnh/video sau xử lý.

## Chạy local trên Windows

Từ `YMo-BE`:

```powershell
python -m venv .local/face-venv
.local/face-venv/Scripts/python.exe -m pip install -r FaceVerification/requirements.txt
.local/face-venv/Scripts/python.exe FaceVerification/download_models.py
.local/face-venv/Scripts/python.exe FaceVerification/run_local.py
```

Backend `.env` (không đưa token vào Driver):

```dotenv
DriverFace__Provider=SelfHosted
DriverFace__ServiceUrl=http://127.0.0.1:8091/
DriverFace__ServiceToken=<chuoi-ngau-nhien-it-nhat-32-ky-tu>
```

Mở terminal khác để chạy Backend. `GET http://127.0.0.1:8091/health` trả ready khi đã nạp và kiểm checksum đủ mô hình. Provider mặc định trong appsettings là Unavailable; không giả lập thành công khi thiếu service/model.

## Docker / Render: m?t container Backend

Dockerfile g?c (target `api`, c?ng l? target cu?i) ??ng g?i c? .NET API v? Python inference. `docker compose up --build -d` kh?ng c?n t?o service face-verifier ri?ng. Worker ch? bind `127.0.0.1:8091`, kh?ng c? port public; API bind `0.0.0.0:$PORT` (m?c ??nh local 8080). Model ???c t?i v? ki?m checksum l?c build, kh?ng t?i l?c x?c minh.

Tr?n Render gi? Web Service Backend hi?n t?i, d?ng Dockerfile g?c v? kh?ng ghi ?? Docker Command. Environment:

```dotenv
DriverFace__Provider=SelfHosted
DriverFace__ServiceUrl=http://127.0.0.1:8091/
DriverFace__ServiceToken=<secret-ngau-nhien-it-nhat-32-ky-tu>
```

Gi? nguy?n c?u h?nh DB/JWT/Cloudinary/CORS hi?n c?; .env kh?ng n?m trong image v? kh?ng t? ???c Render ??c. App v?n d?ng https://ymo-be.onrender.com. Health check Render ??t `/health`. Launcher l?y token Backend truy?n n?i b? cho worker, t?t c? hai khi m?t process l?i v? chuy?n SIGTERM ?? d?ng s?ch. Docker healthcheck ki?m tra c? API v? worker. C?c l?nh CLI seeder/migrate-file ch? ch?y .NET; target `migrations` v?n nh?, kh?ng ch?a Python/model.

Ch? ch?y m?t replica theo cache challenge/replay hi?n t?i. ?o RAM/CPU th?c t? cho c? API v? model; ch?a x?c nh?n ph? h?p g?i Render Free. M?y hi?n t?i ch?a c? Docker n?n ch?a ki?m th? Linux image th?c t?. Rollback b?ng Docker image/commit tr??c; kh?ng c? migration Database m?i. T?t x?c minh b?ng Provider=Unavailable s? t? ch?i b?t Online, kh?ng b? qua x?c minh.

## Model và giới hạn

- YuNet 2023mar: phát hiện mặt/5 điểm mốc; MIT theo notice upstream.
- SFace 2021dec: so khớp 1:1; Apache-2.0 theo OpenCV model directory.
- MiniFASNetV2/V1SE ONNX: PAD ảnh giấy/màn hình; Apache-2.0 theo upstream. Tham khảo nguồn gốc và giấy phép trong `models-manifest.json`, `licenses/`.
- Không huấn luyện AI mới hoặc gọi API trả phí. Đây là PAD mã nguồn mở cơ bản, chưa được chứng nhận eKYC; cần đánh giá false accept/reject, thiết bị, ánh sáng và tấn công replay/deepfake trước vận hành. Các ngưỡng hiện tại chọn thận trọng, không phải độ chính xác đã được xác nhận cho tài xế YMo.
- Một process inference/một instance Backend theo cache xác minh hiện tại. Nhiều replica cần shared replay/challenge store có thao tác atomic.
- Tài khoản demo dùng ảnh stock nên không khớp với người đang thử. Cần ảnh chân dung thật của tài xế, được duyệt theo quy trình hồ sơ; không tự đăng ký lại khuôn mặt chỉ bằng mật khẩu hoặc thêm bypass cho demo/Production.
- Ứng dụng chỉ bật camera sau khi người dùng đồng ý. Capture không thu âm; gián đoạn/hủy không cấp quyền Online. Bản web hướng dẫn dùng app điện thoại.

## API

`POST /api/driver/sessions/eligibility` trả thêm `faceCapture: {motion, durationSeconds}` khi service khả dụng. `POST /api/driver/sessions/verify-face/video` nhận multipart `requestId`, `video`, có JWT tài xế; Backend tự chọn ảnh tham chiếu, không nhận key/score/boolean từ client. Video tối đa 10 MiB, giới hạn 10 lần/phút/tài xế. Kết quả đạt trả verificationToken qua cơ chế cũ; tiếp tục gọi sessions/start. Route token cũ không được dùng để tự khai thành công với provider SelfHosted.
