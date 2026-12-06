using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Data.Sqlite;

namespace CommerceFlow.Tests;

/// <summary>One isolated database. Translate PostgreSQL syntax at the driver boundary so
/// production repositories still own every business query, mutation, and transaction.</summary>
internal sealed class CommerceSqliteConnection() : SqliteConnection("Data Source=:memory:")
{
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
