using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CorporateHRBot.Migrations;

/// <inheritdoc />
public partial class _20261127072331_DropEmbeddingsAsFloatFromDocumentChunksTable : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "EmbeddingJson",
            table: "DocumentChunks");

        migrationBuilder.RenameColumn(
            name: "EmbeddingsNew",
            table: "DocumentChunks",
            newName: "Embeddings");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.RenameColumn(
            name: "Embeddings",
            table: "DocumentChunks",
            newName: "EmbeddingsNew");

        migrationBuilder.AddColumn<string>(
            name: "EmbeddingJson",
            table: "DocumentChunks",
            type: "nvarchar(max)",
            nullable: false,
            defaultValue: "");
    }
}
