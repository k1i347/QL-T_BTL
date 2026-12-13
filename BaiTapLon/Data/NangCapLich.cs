namespace BaiTapLon.Data;

internal static class NangCapLich
{
    internal static string Sql
    {
        get
        {
            using var stream = typeof(NangCapLich).Assembly.GetManifestResourceStream("DieuChinhLich.sql")
                ?? throw new InvalidOperationException("Thiếu script nâng cấp lịch.");
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
    }
}
