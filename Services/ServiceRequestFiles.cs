using System.Text.RegularExpressions;
using YMo_BE.Helpers;

namespace YMo_BE.Services;

public static class ServiceRequestFiles
{
    public static string ContentType(Guid id,string key)
    {
        if(id==Guid.Empty||!Regex.IsMatch(key,$@"\Aservice-requests/{id:D}/[a-zA-Z0-9_-]+\.(jpg|jpeg|png|mp4)\z",RegexOptions.CultureInvariant))
            throw new BusinessException("REQUEST_FILE_INVALID","Tệp không thuộc yêu cầu này.",404);
        return Path.GetExtension(key) switch{".mp4"=>"video/mp4",".png"=>"image/png",_=>"image/jpeg"};
    }
    public static bool ValidSignature(string extension,ReadOnlySpan<byte> bytes)=>extension switch{
        ".jpg" or ".jpeg"=>bytes.Length>=4&&bytes.StartsWith(new byte[]{255,216,255}),
        ".png"=>bytes.Length>=24&&bytes.StartsWith(new byte[]{137,80,78,71,13,10,26,10})&&bytes.Slice(12,4).SequenceEqual("IHDR"u8),
        ".mp4"=>bytes.Length>=12&&bytes.Slice(4,4).SequenceEqual("ftyp"u8)&&(bytes.Slice(8,4).SequenceEqual("isom"u8)||bytes.Slice(8,3).SequenceEqual("iso"u8)&&bytes[11] is >=(byte)'0' and <=(byte)'9'||bytes.Slice(8,4).SequenceEqual("mp41"u8)||bytes.Slice(8,4).SequenceEqual("mp42"u8)||bytes.Slice(8,4).SequenceEqual("avc1"u8)||bytes.Slice(8,4).SequenceEqual("M4V "u8)||bytes.Slice(8,4).SequenceEqual("MSNV"u8)||bytes.Slice(8,4).SequenceEqual("dash"u8)),
        _=>false
    };
}
