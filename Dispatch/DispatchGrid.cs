using H3;
using H3.Algorithms;
using H3.Model;

namespace YMo_BE.Dispatch;

public sealed class DispatchGrid
{
    public static bool Valid(double lat, double lng) => double.IsFinite(lat) && double.IsFinite(lng) && lat is >= -90 and <= 90 && lng is >= -180 and <= 180;
    public string Cell(double lat, double lng, int resolution)
    {
        if (!Valid(lat, lng) || resolution is < 7 or > 10) throw new ArgumentOutOfRangeException(nameof(lat));
        return H3Index.FromLatLng(new LatLng(lat * Math.PI / 180, lng * Math.PI / 180), resolution).ToString();
    }
    public IReadOnlyList<string> Disk(string cell, int ring)
    {
        if (ring is < 0 or > 8) throw new ArgumentOutOfRangeException(nameof(ring));
        var index = new H3Index(cell);
        if (!index.IsValidCell) throw new ArgumentException("Invalid H3 cell.", nameof(cell));
        return index.GridDiskDistances(ring).Select(x => x.Index.ToString()).ToArray();
    }
}
