using System.Text.RegularExpressions;

namespace YMo_BE.Helpers;

public static class DriverPhoneNumber
{
    public static string? Normalize(string? value)
    {
        if(string.IsNullOrWhiteSpace(value))return null;
        if(value.Length>32||value.Any(char.IsControl))throw Invalid();
        var number=Regex.Replace(value.Trim(),@"[ ().-]","");
        if(!Regex.IsMatch(number,@"^\+?[0-9]{7,15}$"))throw Invalid();
        return number;
    }
    private static BusinessException Invalid()=>new("PHONE_NUMBER_INVALID","Nhập số điện thoại hợp lệ gồm 7–15 chữ số, có thể bắt đầu bằng dấu +.",400);
}
