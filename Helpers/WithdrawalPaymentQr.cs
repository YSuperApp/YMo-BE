using System.Text;
using System.Text.RegularExpressions;

namespace YMo_BE.Helpers;

// VietQR account-transfer TLV, NAPAS A000000727. CRC is a non-security transport checksum.
public static class WithdrawalPaymentQr
{
    private static string Field(string id,string value)=>id+Encoding.UTF8.GetByteCount(value).ToString("D2")+value;
    public static string? Build(string bankCode,string account,string amount,string memo)
    {
        var bin=VietQrBankBins.Values.GetValueOrDefault(bankCode);
        if(bin is null||!Regex.IsMatch(account,@"\A[0-9]{1,19}\z")||!Regex.IsMatch(amount,@"\A[1-9][0-9]{0,12}\z")||!Regex.IsMatch(memo,@"\A[A-Z0-9 ]{1,25}\z"))return null;
        var payee=Field("00",bin)+Field("01",account);
        var provider=Field("00","A000000727")+Field("01",payee)+Field("02","QRIBFTTA");
        var payload=Field("00","01")+Field("01","12")+Field("38",provider)+Field("53","704")+Field("54",amount)+Field("58","VN")+Field("62",Field("08",memo))+"6304";
        return payload+Checksum(payload);
    }
    public static string Checksum(string text)
    {
        var crc=0xffff;
        foreach(var value in Encoding.UTF8.GetBytes(text)){crc^=value<<8;for(var bit=0;bit<8;bit++)crc=((crc&0x8000)!=0?(crc<<1)^0x1021:crc<<1)&0xffff;}
        return crc.ToString("X4");
    }
}
