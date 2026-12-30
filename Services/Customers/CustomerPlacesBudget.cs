using Microsoft.Extensions.Options;
using YMo_BE.Helpers;
namespace YMo_BE.Services.Customers;
// Process-local DEV spend/abuse guard, not an account-level or multi-instance billing cap.
public sealed class CustomerPlacesBudget(IOptions<CustomerPlacesOptions> settings, TimeProvider? clock = null)
{
    private readonly object gate = new();
    private long minute = -1, day = -1;
    private int minuteCount, dayCount;
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    public void Take()
    {
        lock (gate) {
            var now = time.GetUtcNow().ToUnixTimeSeconds();
            if (minute != now / 60) { minute = now / 60; minuteCount = 0; }
            if (day != now / 86400) { day = now / 86400; dayCount = 0; }
            if (minuteCount >= settings.Value.RequestsPerMinute || dayCount >= settings.Value.RequestsPerDay)
                throw new BusinessException("PLACES_RATE_LIMITED", "Tìm địa điểm đang tạm giới hạn. Vui lòng thử lại sau.", 429);
            minuteCount++; dayCount++;
        }
    }
}
