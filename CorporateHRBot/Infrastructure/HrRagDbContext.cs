using CorporateHRBot.Entities;
using Microsoft.EntityFrameworkCore;

namespace CorporateHRBot.Infrastructure;

public class HrRagDbContext : DbContext
{
    public HrRagDbContext(DbContextOptions<HrRagDbContext> options) : base(options) { }

    public DbSet<DocumentChunkEntity> DocumentChunks => Set<DocumentChunkEntity>();
    public DbSet<LexicalSearchResult> LexicalSearchResults => Set<LexicalSearchResult>();


    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<DocumentChunkEntity>()
            .HasIndex(d => d.FileName);

        modelBuilder.Entity<DocumentChunkEntity>()
            .Property(d => d.FileName)
            .HasMaxLength(255);

        modelBuilder.Entity<DocumentChunkEntity>()
            .Property(x => x.Embeddings)
            .HasColumnType("vector(1536)")
            .IsRequired(false);

        modelBuilder.Entity<DocumentChunkEntity>()
            .Property(x => x.Content)
            .HasColumnType("nvarchar(max)");

        modelBuilder.Entity<DocumentChunkEntity>()
            .HasFullTextIndex(nameof(DocumentChunkEntity.Content), nameof(DocumentChunkEntity.FileName))
            .UseKeyIndex("PK_DocumentChunks")
            .HasChangeTracking(FullTextChangeTracking.Auto);

        modelBuilder.Entity<LexicalSearchResult>(entity =>
        {
            entity.HasNoKey();
            entity.ToView(null);
        });
    }
}