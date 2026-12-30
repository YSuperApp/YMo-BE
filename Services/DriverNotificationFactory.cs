using YMo_BE.Data;
using YMo_BE.Dispatch;
using YMo_BE.Entities;
using YMo_BE.Enums;
using YMo_BE.Interfaces;

namespace YMo_BE.Services;

// Explicitly called before business SaveChanges; the caller owns the transaction.
public static class DriverNotificationFactory
{
    public static string ReviewState(DriverAggregate d) => System.Text.Json.JsonSerializer.Serialize(new object?[] {
        d.Profile.Status, d.Vehicle?.Status,
        d.Documents?.IdentityCard?.Status, d.Documents?.IdentityCard?.RejectionReason,
        d.Documents?.DrivingLicense?.Status, d.Documents?.DrivingLicense?.RejectionReason,
        d.Documents?.VehicleRegistration?.Status, d.Documents?.VehicleRegistration?.RejectionReason,
        d.Documents?.VehicleInspection?.Status, d.Documents?.VehicleInspection?.RejectionReason });

    public static void ProfileChanged(AppDbContext db, DriverAggregate d)
    {
        var title = d.Profile.Status switch {
            DriverStatus.Active => "Hồ sơ tài xế đã được duyệt",
            DriverStatus.Pending => "Đã tiếp nhận hồ sơ tài xế",
            DriverStatus.Rejected => "Hồ sơ tài xế chưa được duyệt",
            DriverStatus.Suspended => "Tài khoản tài xế bị tạm ngưng",
            DriverStatus.RequiresUpdate => "Hồ sơ cần bổ sung thông tin",
            _ => "Cập nhật hồ sơ tài xế"
        };
        db.DriverNotifications.Add(new() { DriverAccountId = d.Profile.AccountId, Type = DriverNotificationType.Profile,
            Title = title, Body = "Thông tin xét duyệt hồ sơ hoặc phương tiện đã thay đổi. Vui lòng kiểm tra hồ sơ để xem chi tiết.",
            CreatedAt = DateTimeOffset.UtcNow, IdempotencyKey = $"profile:{d.Profile.Id:D}:{Guid.NewGuid():D}" });
    }
    public static void TripChanged(AppDbContext db, Guid accountId, TripAssignment assignment, DateTimeOffset now)
    {
        if (assignment.Status is not (TripAssignmentStatus.Completed or TripAssignmentStatus.Cancelled)) return;
        db.DriverNotifications.Add(new() { DriverAccountId = accountId, Type = DriverNotificationType.Trip, TripId = assignment.TripId,
            Title = assignment.Status == TripAssignmentStatus.Completed ? "Chuyến xe đã hoàn thành" : "Chuyến xe đã bị hủy",
            Body = assignment.Status == TripAssignmentStatus.Completed ? "Chuyến đi đã hoàn tất. Bạn có thể xem lại trong lịch sử chuyến đi." :
                assignment.CancelledBy == TripCancellationActor.Customer ? "Khách hàng đã hủy chuyến đi." : "Bạn đã hủy nhận chuyến đi này.",
            CreatedAt = now, IdempotencyKey = $"assignment:{assignment.Id:D}:{(int)assignment.Status}" });
    }
}
