using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CorporateHRBot.Migrations;

/// <inheritdoc />
public partial class _20261127075142_AddFullTextIndexToDocumentChunksTable : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF NOT EXISTS
            (
                SELECT 1
                FROM sys.fulltext_catalogs
                WHERE name = N'CorporateHRBotFullTextCatalog'
            )
            BEGIN
                CREATE FULLTEXT CATALOG CorporateHRBotFullTextCatalog
                AS DEFAULT;
            END;
            """,
            suppressTransaction: true);

        migrationBuilder.Sql(
            """
            IF NOT EXISTS
            (
                SELECT 1
                FROM sys.fulltext_indexes
                WHERE object_id = OBJECT_ID(N'dbo.DocumentChunks')
            )
            BEGIN
                CREATE FULLTEXT INDEX ON dbo.DocumentChunks
                (
                    Content LANGUAGE 1033,
                    FileName LANGUAGE 1033
                )
                KEY INDEX PK_DocumentChunks
                WITH CHANGE_TRACKING AUTO;
            END;
            """,
            suppressTransaction: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_DocumentChunks_Content_FileName",
            table: "DocumentChunks")
            .Annotation("SqlServer:FullTextChangeTracking", FullTextChangeTracking.Auto)
            .Annotation("SqlServer:FullTextIndex", "PK_DocumentChunks");
    }
}
