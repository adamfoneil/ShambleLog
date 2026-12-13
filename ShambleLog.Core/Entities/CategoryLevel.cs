using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace ShambleLog.Core.Entities;

[DebuggerDisplay("{Category} - {Level}")]
public class CategoryLevel
{
    /// <summary>
    /// "Default" matches against undefined categories, otherwise we match the most specific defined Category against LogEntry.Category
    /// </summary>
    [Key]
    public string Category { get; set; } = string.Empty;
    public LogLevel Level { get; set; }
    /// <summary>
    /// indicates this was created as an elevation from a lower level, and can be removed when the debugging need is over. 
    /// This is used to avoid cluttering the database with temporary category levels that were created for debugging purposes.
    /// </summary>
    public bool IsTemporary { get; set; }
    public int? RetentionDays { get; set; }
}
