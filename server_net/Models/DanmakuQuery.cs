using System.ComponentModel.DataAnnotations;

namespace Danmu.Server.Models;

/// <summary>时间为 Unix 毫秒。RowId 仅用于同一场次中同一毫秒的多条消息定位。</summary>
public sealed class DanmakuQuery
{
    [MaxLength(200)] public string? Search { get; set; }
    [MaxLength(100)] public string? Author { get; set; }
    [MaxLength(32)] public string? AuthorUid { get; set; }
    [RegularExpression("comment|super_chat|gift|guard")]
    public string? EventType { get; set; }
    public long? From { get; set; }
    public long? To { get; set; }
    public long? At { get; set; }
    public long? RowId { get; set; }
    public bool Last { get; set; }
    public bool IncludeTimeline { get; set; }

    public bool Matches(DanmakuMessage m)
    {
        if (m.Timestamp < From || m.Timestamp > To) return false;
        if (EventType == "gift")
        {
            if (m.Type is not ("gift" or "give_gift" or "gift_combo")) return false;
        }
        else if (!string.IsNullOrEmpty(EventType) && m.Type != EventType) return false;
        if (!string.IsNullOrEmpty(AuthorUid) && m.Sender.Uid != AuthorUid) return false;
        if (!string.IsNullOrEmpty(Author) && !m.Sender.Name.Contains(Author, StringComparison.OrdinalIgnoreCase)) return false;
        return string.IsNullOrEmpty(Search)
            || m.Text?.Contains(Search, StringComparison.OrdinalIgnoreCase) == true
            || m.TextJpn?.Contains(Search, StringComparison.OrdinalIgnoreCase) == true
            || m.Name?.Contains(Search, StringComparison.OrdinalIgnoreCase) == true;
    }

    public (int Page, int? Index) Locate(int page, int size, int count, int before)
    {
        if (count == 0 || (At == null && !Last)) return (page, null);
        var index = Last ? count - 1 : Math.Min(before, count - 1);
        return (index / size + 1, index % size);
    }
}

public sealed record DanmakuPage(List<DanmakuMessage> Messages, int Total, int Page, int? Index, List<long[]>? Timeline);
