namespace ShambleLog.Core.Entities;

public class SavedSearch
{
    public int Id { get; set; }    
    public string Name { get; set; } = default!;
    /// <summary>
    /// json serialized LogQuery.Criteria
    /// </summary>
    public string Criteria { get; set; } = default!;
}
