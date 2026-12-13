using Dapper;
using HelpDesk.Core.Entities;
using HelpDesk.Core.Enums;
using HelpDesk.Core.Interfaces;
using Npgsql;

namespace HelpDesk.Data;

public class TicketRepository : ITicketRepository
{
    private readonly string _connectionString;
    public TicketRepository(string connectionString) => _connectionString = connectionString;

    public async Task<Ticket?> GetByIdAsync(int id)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        const string sql = @"SELECT id AS Id, author_id AS AuthorId, equipment_id AS EquipmentId, assignee_id AS AssigneeId, title AS Title, description AS Description, priority::text AS Priority, status::text AS Status, created_at AS CreatedAt FROM tickets WHERE id = @Id;";
        var row = await conn.QueryFirstOrDefaultAsync<TicketDto>(sql, new { Id = id });
        if (row == null) return null;

        var ticket = row.ToEntity();
        const string hSql = @"SELECT id AS Id, ticket_id AS TicketId, from_status::text AS FromStatus, to_status::text AS ToStatus, changed_at AS ChangedAt, changed_by_id AS ChangedById FROM ticket_status_history WHERE ticket_id = @TicketId ORDER BY changed_at;";
        ticket.StatusHistory = (await conn.QueryAsync<HistoryDto>(hSql, new { TicketId = id })).Select(r => r.ToEntity()).ToList();
        return ticket;
    }

    public async Task<IEnumerable<Ticket>> GetAllAsync()
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        const string sql = @"SELECT id AS Id, author_id AS AuthorId, equipment_id AS EquipmentId, assignee_id AS AssigneeId, title AS Title, description AS Description, priority::text AS Priority, status::text AS Status, created_at AS CreatedAt FROM tickets ORDER BY id DESC;";
        var tickets = (await conn.QueryAsync<TicketDto>(sql)).Select(r => r.ToEntity()).ToList();

        const string hSql = @"SELECT id AS Id, ticket_id AS TicketId, from_status::text AS FromStatus, to_status::text AS ToStatus, changed_at AS ChangedAt, changed_by_id AS ChangedById FROM ticket_status_history ORDER BY changed_at;";
        var historyMap = (await conn.QueryAsync<HistoryDto>(hSql)).Select(h => h.ToEntity()).GroupBy(h => h.TicketId).ToDictionary(g => g.Key, g => g.ToList());

        foreach (var t in tickets)
            if (historyMap.TryGetValue(t.Id, out var list)) t.StatusHistory = list;

        return tickets;
    }

    public async Task<int> CreateAsync(Ticket ticket)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();

        const string insertTicket = @"INSERT INTO tickets (author_id, equipment_id, assignee_id, title, description, priority, status, created_at) VALUES (@AuthorId, @EquipmentId, @AssigneeId, @Title, @Description, @Priority, @Status, @CreatedAt) RETURNING id;";
        var newId = await conn.ExecuteScalarAsync<int>(insertTicket, new
        {
            ticket.AuthorId,
            ticket.EquipmentId,
            ticket.AssigneeId,
            ticket.Title,
            ticket.Description,
            Priority = ticket.Priority.ToString(),
            Status = ticket.Status.ToString(),
            ticket.CreatedAt
        }, tx);

        const string insertHistory = @"INSERT INTO ticket_status_history (ticket_id, from_status, to_status, changed_at, changed_by_id) VALUES (@TicketId, NULL, @ToStatus, @ChangedAt, @ChangedById);";
        await conn.ExecuteAsync(insertHistory, new { TicketId = newId, ToStatus = ticket.Status.ToString(), ChangedAt = ticket.CreatedAt, ChangedById = ticket.AuthorId }, tx);

        await tx.CommitAsync();
        ticket.Id = newId;
        return newId;
    }

    public async Task UpdateAsync(Ticket ticket)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        const string sql = @"UPDATE tickets SET assignee_id = @AssigneeId, title = @Title, description = @Description, priority = @Priority WHERE id = @Id;";
        await conn.ExecuteAsync(sql, new { ticket.Id, ticket.AssigneeId, ticket.Title, ticket.Description, Priority = ticket.Priority.ToString() });
    }

    public async Task ChangeStatusWithHistoryAsync(int ticketId, Status newStatus, TicketStatusHistory historyEntry)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();

        await conn.ExecuteAsync("UPDATE tickets SET status = @Status WHERE id = @Id;", new { Id = ticketId, Status = newStatus.ToString() }, tx);
        const string historySql = @"INSERT INTO ticket_status_history (ticket_id, from_status, to_status, changed_at, changed_by_id) VALUES (@TicketId, @FromStatus, @ToStatus, @ChangedAt, @ChangedById);";
        await conn.ExecuteAsync(historySql, new
        {
            historyEntry.TicketId,
            FromStatus = historyEntry.FromStatus?.ToString(),
            ToStatus = historyEntry.ToStatus.ToString(),
            historyEntry.ChangedAt,
            historyEntry.ChangedById
        }, tx);

        await tx.CommitAsync();
    }

    private class TicketDto
    {
        public int Id { get; set; }
        public int AuthorId { get; set; }
        public int EquipmentId { get; set; }
        public int? AssigneeId { get; set; }
        public string Title { get; set; } = string.Empty;
        public string? Description { get; set; }
        public string Priority { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public DateTimeOffset CreatedAt { get; set; }
        public Ticket ToEntity() => new() { Id = Id, AuthorId = AuthorId, EquipmentId = EquipmentId, AssigneeId = AssigneeId, Title = Title, Description = Description, Priority = Enum.Parse<Priority>(Priority), Status = Enum.Parse<Status>(Status), CreatedAt = CreatedAt };
    }

    private class HistoryDto
    {
        public int Id { get; set; }
        public int TicketId { get; set; }
        public string? FromStatus { get; set; }
        public string ToStatus { get; set; } = string.Empty;
        public DateTimeOffset ChangedAt { get; set; }
        public int ChangedById { get; set; }
        public TicketStatusHistory ToEntity() => new() { Id = Id, TicketId = TicketId, FromStatus = string.IsNullOrEmpty(FromStatus) ? null : Enum.Parse<Status>(FromStatus), ToStatus = Enum.Parse<Status>(ToStatus), ChangedAt = ChangedAt, ChangedById = ChangedById };
    }
}
