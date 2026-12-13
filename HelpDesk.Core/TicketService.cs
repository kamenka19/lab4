using HelpDesk.Core.Entities;
using HelpDesk.Core.Enums;
using HelpDesk.Core.Exceptions;
using HelpDesk.Core.Interfaces;

namespace HelpDesk.Core.Services;

public class TicketService
{
    private readonly ITicketRepository _ticketRepo;
    private readonly IEmployeeRepository _employeeRepo;
    private readonly IEquipmentRepository _equipmentRepo;
    private readonly StatusTransitionValidator _transitionValidator;
    private readonly SlaCalculator _slaCalculator;

    public TicketService(
        ITicketRepository ticketRepo,
        IEmployeeRepository employeeRepo,
        IEquipmentRepository equipmentRepo,
        StatusTransitionValidator transitionValidator,
        SlaCalculator slaCalculator)
    {
        _ticketRepo = ticketRepo;
        _employeeRepo = employeeRepo;
        _equipmentRepo = equipmentRepo;
        _transitionValidator = transitionValidator;
        _slaCalculator = slaCalculator;
    }

    public async Task<int> CreateTicketAsync(Ticket ticket, DateTimeOffset? nowUtc = null)
    {
        if (string.IsNullOrWhiteSpace(ticket.Title))
            throw new DomainException("Title cannot be empty.");
        if (ticket.Title.Length > 200)
            throw new DomainException("Title cannot exceed 200 characters.");
        if (ticket.Description != null && ticket.Description.Length > 2000)
            throw new DomainException("Description cannot exceed 2000 characters.");
        if (!Enum.IsDefined(typeof(Priority), ticket.Priority))
            throw new DomainException("Unknown Priority value.");

        _ = await _employeeRepo.GetByIdAsync(ticket.AuthorId)
            ?? throw new NotFoundException($"Автор с ID={ticket.AuthorId} не найден.");
        _ = await _equipmentRepo.GetByIdAsync(ticket.EquipmentId)
            ?? throw new NotFoundException($"Оборудование с ID={ticket.EquipmentId} не найдено.");

        if (ticket.AssigneeId.HasValue)
        {
            _ = await _employeeRepo.GetByIdAsync(ticket.AssigneeId.Value)
                ?? throw new NotFoundException($"Исполнитель с ID={ticket.AssigneeId} не найден.");
        }

        ticket.Status = Status.New;
        ticket.CreatedAt = nowUtc ?? DateTimeOffset.UtcNow;
        return await _ticketRepo.CreateAsync(ticket);
    }

    public async Task AssignExecutorAsync(int ticketId, int employeeId)
    {
        var ticket = await _ticketRepo.GetByIdAsync(ticketId)
            ?? throw new NotFoundException($"Заявка с ID={ticketId} не найдена.");
        var employee = await _employeeRepo.GetByIdAsync(employeeId)
            ?? throw new NotFoundException($"Сотрудник с ID={employeeId} не найден.");

        if (ticket.Status is Status.Closed or Status.Cancelled)
            throw new DomainException("Нельзя назначить исполнителя на закрытую или отменённую заявку.");

        ticket.AssigneeId = employee.Id;
        await _ticketRepo.UpdateAsync(ticket);
    }

    public async Task ChangeStatusAsync(int ticketId, Status newStatus, int changedByEmployeeId, DateTimeOffset? nowUtc = null)
    {
        var ticket = await _ticketRepo.GetByIdAsync(ticketId)
            ?? throw new NotFoundException($"Заявка с ID={ticketId} не найдена.");

        if (!_transitionValidator.IsTransitionAllowed(ticket.Status, newStatus))
            throw new DomainException($"Недопустимый переход из {ticket.Status} в {newStatus}.");

        var historyEntry = new TicketStatusHistory
        {
            TicketId = ticket.Id,
            FromStatus = ticket.Status,
            ToStatus = newStatus,
            ChangedAt = nowUtc ?? DateTimeOffset.UtcNow,
            ChangedById = changedByEmployeeId
        };

        ticket.Status = newStatus;
        await _ticketRepo.ChangeStatusWithHistoryAsync(ticket.Id, newStatus, historyEntry);
    }

    public async Task<IEnumerable<Ticket>> GetOverdueTicketsAsync(DateTimeOffset? nowUtc = null)
    {
        var currentTime = nowUtc ?? DateTimeOffset.UtcNow;
        var allTickets = await _ticketRepo.GetAllAsync();
        return allTickets.Where(t => _slaCalculator.IsOverdue(t.CreatedAt, t.Priority, t.Status, currentTime)).ToList();
    }

    public async Task<TicketStatistics> GetStatisticsAsync(DateTimeOffset? nowUtc = null)
    {
        var currentTime = nowUtc ?? DateTimeOffset.UtcNow;
        var tickets = (await _ticketRepo.GetAllAsync()).ToList();

        var stats = new TicketStatistics
        {
            CountByStatus = Enum.GetValues<Status>().ToDictionary(s => s, s => tickets.Count(t => t.Status == s)),
            OverdueCount = tickets.Count(t => _slaCalculator.IsOverdue(t.CreatedAt, t.Priority, t.Status, currentTime))
        };

        var closedTickets = tickets
            .Where(t => t.Status is Status.Resolved or Status.Closed && t.StatusHistory.Any())
            .ToList();

        if (closedTickets.Any())
        {
            stats.AverageResolutionHours = closedTickets
                .Average(t => (t.StatusHistory.Max(h => h.ChangedAt) - t.CreatedAt).TotalHours);
        }

        return stats;
    }

    public async Task SoftDeleteEmployeeAsync(int employeeId)
    {
        var employee = await _employeeRepo.GetByIdAsync(employeeId)
            ?? throw new NotFoundException($"Сотрудник с ID={employeeId} не найден.");

        var allTickets = await _ticketRepo.GetAllAsync();
        bool hasActiveTickets = allTickets.Any(t =>
            t.AssigneeId == employee.Id &&
            t.Status is Status.New or Status.InProgress or Status.Resolved);

        if (hasActiveTickets)
            throw new DomainException("Невозможно удалить сотрудника, так как на него назначены незакрытые заявки.");

        await _employeeRepo.SoftDeleteAsync(employee.Id);
    }
}
