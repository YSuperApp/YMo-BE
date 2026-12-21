using System.Globalization;
using System.Text;

namespace YMo_BE.Data;

internal static class DriverDemoArtwork
{
    public static IReadOnlyDictionary<string, byte[]> Create()
    {
        Dictionary<string, byte[]> assets = [];
        foreach (var (kind, title) in new[] { ("identity", "CCCD"), ("license", "GIẤY PHÉP LÁI XE A1"), ("registration", "GIẤY ĐĂNG KÝ XE MÁY") })
            foreach (var side in new[] { "front", "back" })
            {
                var label = side == "front" ? "MẶT TRƯỚC" : "MẶT SAU";
                var number = kind switch { "identity" => "DEMO-CCCD-000001", "license" => "DEMO-A1-000001", _ => "DEMO-DKX-000001" };
                var svg = $$"""
                    <svg xmlns="http://www.w3.org/2000/svg" width="1000" height="640" viewBox="0 0 1000 640">
                      <rect width="1000" height="640" rx="32" fill="#eff6ff"/>
                      <rect x="12" y="12" width="976" height="616" rx="24" fill="none" stroke="#ed8a00" stroke-width="10"/>
                      <text x="50" y="68" fill="#0751c9" font-family="sans-serif" font-size="25" font-weight="bold">YMO — DỮ LIỆU KIỂM THỬ</text>
                      <text x="50" y="130" fill="#122448" font-family="sans-serif" font-size="31" font-weight="bold">{{title}} · {{label}}</text>
                      <rect x="50" y="175" width="180" height="220" rx="12" fill="#d4e7ff"/>
                      <circle cx="140" cy="240" r="35" fill="#82ade8"/><path d="M75 360 Q75 285 140 285 Q205 285 205 360Z" fill="#82ade8"/>
                      <text x="270" y="215" fill="#23395a" font-family="sans-serif" font-size="25">NGUYỄN MINH HOÀNG (DEMO)</text>
                      <text x="270" y="263" fill="#23395a" font-family="sans-serif" font-size="24">Ngày sinh: 15/08/1998 · Nam</text>
                      <text x="270" y="311" fill="#23395a" font-family="sans-serif" font-size="24">Số mẫu: {{number}}</text>
                      <text x="270" y="359" fill="#23395a" font-family="sans-serif" font-size="24">TP. Hồ Chí Minh · 59-X1 000.00</text>
                      <text x="500" y="480" text-anchor="middle" fill="#dc6803" font-family="sans-serif" font-size="96" font-weight="bold">DEMO / SAMPLE</text>
                      <text x="500" y="540" text-anchor="middle" fill="#122448" font-family="sans-serif" font-size="25">KHÔNG CÓ GIÁ TRỊ PHÁP LÝ</text>
                      <text x="500" y="585" text-anchor="middle" fill="#526481" font-family="sans-serif" font-size="21">Hình mô phỏng nguyên bản · Không phải giấy tờ do cơ quan nhà nước cấp</text>
                    </svg>
                    """;
                assets[$"{kind}-{side}.svg"] = Encoding.UTF8.GetBytes(svg);
            }
        assets["contract-demo.pdf"] = ContractPdf();
        return assets;
    }

    private static byte[] ContractPdf()
    {
        string[] lines = ["YMO DRIVER - DEMO AGREEMENT", "DEMO / SAMPLE - NOT LEGALLY VALID", "Reference: DEMO-YMO-DRIVER-000001", "Driver: Nguyen Minh Hoang (fictional test profile)",
            "Date of birth: 1998-08-15", "Vehicle: Honda motorcycle - blue - 59-X1 000.00", "1. This document exists only for application testing.",
            "2. It does not form an employment or cooperation contract.", "3. No payments, real identity checks or legal rights are created.", "4. Identity and vehicle document illustrations are synthetic.",
            "5. Face verification is NOT bypassed by this demo account.", "DEMO ACCEPTED - NOT A REAL SIGNATURE" ];
        var content = new StringBuilder("BT /F1 19 Tf 45 790 Td 0.04 0.2 0.5 rg\n");
        foreach (var line in lines) content.Append('(').Append(line.Replace("(", "\\(").Replace(")", "\\)")).Append(") Tj 0 -42 Td /F1 12 Tf\n");
        content.Append("ET\n");
        string[] objects = ["<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>", $"<< /Length {content.Length} >>\nstream\n{content}endstream" ];
        var pdf = new StringBuilder("%PDF-1.4\n"); var offsets = new List<int>();
        for (var i = 0; i < objects.Length; i++) { offsets.Add(pdf.Length); pdf.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n"); }
        var xref = pdf.Length; pdf.Append($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets) pdf.Append(offset.ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        pdf.Append($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }
}
