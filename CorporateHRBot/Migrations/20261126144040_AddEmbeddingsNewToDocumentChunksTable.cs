using Microsoft.Data.SqlTypes;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CorporateHRBot.Migrations;

/// <inheritdoc />
public partial class _20261126144040_AddEmbeddingsNewToDocumentChunksTable : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<SqlVector<float>>(
            name: "EmbeddingsNew",
            table: "DocumentChunks",
            type: "vector(1536)",
            nullable: true);

        migrationBuilder.Sql("""
            UPDATE [DocumentChunks]
            SET [EmbeddingJson] = CONVERT(nvarchar(max), [EmbeddingsNew]);
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "EmbeddingsNew",
            table: "DocumentChunks");
    }
}
