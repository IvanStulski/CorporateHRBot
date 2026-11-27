using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CorporateHRBot.Migrations;

/// <inheritdoc />
public partial class _20261127082141_AddSearchDocumentChunksByKeywordsProcedure : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE OR ALTER PROCEDURE dbo.SearchDocumentChunksByKeywords
                @SearchQuery NVARCHAR(4000),
                @TopK INT
            AS
            BEGIN
                SET NOCOUNT ON;

                SELECT TOP (@TopK)
                    CONVERT(uniqueidentifier, ft.[KEY]) AS Id,
                    ft.[RANK] AS Rank
                FROM CONTAINSTABLE
                (
                    dbo.DocumentChunks,
                    (Content, FileName),
                    @SearchQuery,
                    LANGUAGE 1033
                ) AS ft
                ORDER BY ft.[RANK] DESC;
            END;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP PROCEDURE IF EXISTS dbo.SearchDocumentChunksByKeywords;");
    }
}
