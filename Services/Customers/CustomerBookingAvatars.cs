using Microsoft.EntityFrameworkCore;
using YMo_BE.Dispatch;
using YMo_BE.DTOs.Customers;
using YMo_BE.Helpers;

namespace YMo_BE.Services.Customers;

public sealed partial class CustomerBookingService
{
    private static bool PublicAvatar(string? reference) => reference is {Length: > 0 and <= 2048} &&
        !reference.Any(char.IsControl) && Uri.TryCreate(reference,UriKind.Absolute,out var uri) &&
        uri.Scheme == "https" && string.IsNullOrEmpty(uri.UserInfo);
    private static bool DisplayableAvatar(Guid driverId,string? reference) => PublicAvatar(reference) ||
        PrivateDocumentReferences.IsOwned(driverId,reference) &&
        new[]{".png",".jpg",".jpeg",".webp"}.Contains(Path.GetExtension(reference!).ToLowerInvariant());

    // Only the trip owner can read the current assigned/completed driver's profile photo.
    // Storage keys, driver identifiers and private delivery URLs never enter the customer contract.
    public async Task<CustomerDriverAvatar> DriverAvatarAsync(CustomerIdentity owner,Guid id,CancellationToken ct)
    {
        RequireEnabled();
        var trip=await Owned(owner).AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id,ct)??throw Missing();
        var assignment=trip.Status==DispatchTripStatus.Completed
            ? trip.Assignments.SingleOrDefault(x=>x.Status==TripAssignmentStatus.Completed)
            : trip.Status is DispatchTripStatus.Assigned or DispatchTripStatus.InProgress
                ? trip.Assignments.SingleOrDefault(x=>x.EndedAt==null) : null;
        if(assignment is null)throw MissingAvatar();
        var reference=await db.DriverProfiles.AsNoTracking().Where(x=>x.Id==assignment.DriverId).Select(x=>x.AvatarUrl).SingleOrDefaultAsync(ct);
        if(!DisplayableAvatar(assignment.DriverId,reference))throw MissingAvatar();
        // Legacy public HTTPS photos are passed through without fetching arbitrary hosts server-side.
        if(PublicAvatar(reference))return new(reference!);
        if(avatarFiles is null)throw new BusinessException("FILE_STORAGE_UNAVAILABLE","Chưa tải được ảnh tài xế.",503);
        var file=await avatarFiles.OpenReadAsync(assignment.DriverId,reference!,ct);
        await using var stream=file.Stream;
        if(file.ContentType is not ("image/jpeg" or "image/png" or "image/webp"))throw MissingAvatar();
        await using var buffer=await DriverFileKeys.ReadBoundedAsync(stream,ct);
        return new($"data:{file.ContentType};base64,{Convert.ToBase64String(buffer.ToArray())}");
    }
    private static BusinessException MissingAvatar()=>new("DRIVER_AVATAR_NOT_FOUND","Chưa có ảnh tài xế.",404);
}
