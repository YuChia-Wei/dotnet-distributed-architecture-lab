using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Dapper;
using Microsoft.Data.Sqlite;

namespace CommerceFlow.Tests;

/// <summary>One isolated database. Translate PostgreSQL syntax at the driver boundary so
/// production repositories still own every business query, mutation, and transaction.</summary>
internal sealed class CommerceSqliteConnection() : SqliteConnection("Data Source=:memory:")
{
    // SQLite returns TEXT for UUID and INTEGER/REAL for NUMERIC. Register these once
    // in this isolated test assembly so the production Dapper queries can bind product rows.
    static CommerceSqliteConnection()
    {
        SqlMapper.AddTypeHandler(new SqliteGuidHandler());
        SqlMapper.AddTypeHandler(new SqliteDecimalHandler());
    }

    private sealed class SqliteGuidHandler : SqlMapper.TypeHandler<Guid>
    {
        public override Guid Parse(object value) => Guid.Parse((string)value);
        public override void SetValue(IDbDataParameter parameter, Guid value) => parameter.Value = value;
    }

    private sealed class SqliteDecimalHandler : SqlMapper.TypeHandler<decimal>
    {
        public override decimal Parse(object value) => Convert.ToDecimal(value, CultureInfo.InvariantCulture);
        public override void SetValue(IDbDataParameter parameter, decimal value) => parameter.Value = value;
    }

    protected override DbCommand CreateDbCommand() => new CommerceSqliteCommand { Connection = this };

    private sealed class CommerceSqliteCommand : SqliteCommand
    {
        [AllowNull]
        public override string CommandText
        {
            get => base.CommandText;
            set => base.CommandText = value?
                .Replace("::jsonb", "", StringComparison.Ordinal)
                .Replace(" FOR UPDATE", "", StringComparison.Ordinal);
        }
    }
}
