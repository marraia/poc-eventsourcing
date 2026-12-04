namespace Payments.Infrastructure.MySql;

public sealed class MySqlOptions
{
    public const string SectionName = "MySql";

    /// <summary>GuidFormat=Char36: colunas CHAR(36) são lidas e gravadas como Guid.</summary>
    public string ConnectionString { get; set; } =
        "Server=localhost;Port=13306;Database=payments;User ID=payments;Password=payments;GuidFormat=Char36";
}
