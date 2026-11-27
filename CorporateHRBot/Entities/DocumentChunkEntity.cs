using Microsoft.Data.SqlTypes;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;

namespace CorporateHRBot.Entities;

public class DocumentChunkEntity
{
    public Guid Id { get; set; }
    public string FileName { get; set; } = "";
    public int ChunkIndex { get; set; }
    public string Content { get; set; }
    public SqlVector<float>? Embeddings { get; set; }
}
