using HelpDesk.Core.Enums;

namespace HelpDesk.Core.Entities;

public class Employee
{
    public int Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Position { get; set; } = string.Empty;
    public string Department { get; set; } = string.Empty;
    public bool IsDeleted { get; set; }
}

public class Equipment
{
    public int Id { get; set; }
    public string InventoryNumber { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Department { get; set; } = string.Empty;
    public bool IsDeleted { get; set; }
}

public class Ticket
{
    public int Id { get; set; }
    public int AuthorId { get; set; }
    public int EquipmentId { get; set; }
    public int? AssigneeId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public Priority Priority { get; set; }
    public Status Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public List<TicketStatusHistory> StatusHistory { get; set; } = new();
}

public class TicketStatusHistory
{
    public int Id { get; set; }
    public int TicketId { get; set; }
    public Status? FromStatus { get; set; }
    public Status ToStatus { get; set; }
    public DateTimeOffset ChangedAt { get; set; }
    public int ChangedById { get; set; }
}

public class TicketStatistics
{
    public Dictionary<Status, int> CountByStatus { get; set; } = new();
    public double AverageResolutionHours { get; set; }
    public int OverdueCount { get; set; }
}
