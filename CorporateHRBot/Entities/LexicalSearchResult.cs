namespace CorporateHRBot.Entities;

public sealed class LexicalSearchResult
{
    public Guid Id { get; set; }
    public int Rank { get; set; }
    public string Content { get; set; }
}
