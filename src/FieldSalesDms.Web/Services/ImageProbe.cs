namespace FieldSalesDms.Web.Services;

/// <summary>Nhận ra ảnh JPEG, PNG theo nội dung (không tin tên file) và đọc kích thước mà không giải mã ảnh.</summary>
public static class ImageProbe
{
    public static bool TryRead(ReadOnlySpan<byte> head, out string contentType, out int width, out int height)
    {
        (contentType, width, height) = ("", 0, 0);
        if (head.Length >= 24 && head.StartsWith<byte>([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
        {
            width = BigEndian(head.Slice(16, 4));
            height = BigEndian(head.Slice(20, 4));
            contentType = "image/png";
            return width > 0 && height > 0;
        }
        if (head.Length < 4 || !head.StartsWith<byte>([0xFF, 0xD8, 0xFF])) return false;

        var i = 2;
        while (i + 3 < head.Length)
        {
            if (head[i] != 0xFF) return false;
            var marker = head[i + 1];
            if (marker == 0xFF) { i++; continue; } // byte đệm
            if (marker is 0xD8 or 0x01 or >= 0xD0 and <= 0xD7) { i += 2; continue; } // không có độ dài
            if (marker is 0xD9 or 0xDA) return false; // hết phần đầu mà chưa thấy kích thước
            var length = (head[i + 2] << 8) | head[i + 3];
            if (marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
            {
                if (i + 9 > head.Length) return false;
                height = (head[i + 5] << 8) | head[i + 6];
                width = (head[i + 7] << 8) | head[i + 8];
                contentType = "image/jpeg";
                return width > 0 && height > 0;
            }
            if (length < 2) return false;
            i += 2 + length;
        }
        return false;
    }

    private static int BigEndian(ReadOnlySpan<byte> b) => (b[0] << 24) | (b[1] << 16) | (b[2] << 8) | b[3];
}
