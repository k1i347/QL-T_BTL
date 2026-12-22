namespace BaiTapLon.Data;

internal static class NangCapLich
{
    private static string DocTaiNguyen(string logicalName)
    {
        using var stream = typeof(NangCapLich).Assembly.GetManifestResourceStream(logicalName)
            ?? throw new InvalidOperationException($"Thiếu script nâng cấp: {logicalName}");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    internal static string Sql => DocTaiNguyen("DieuChinhLich.sql");
    internal static string SqlQlxl => DocTaiNguyen("NangCapNghiepVuQLXL.sql");
    internal static string SqlDbTkb => DocTaiNguyen("BoSungChuanDbTKB.sql");
}
