using HelpDesk.Core.Entities;
using HelpDesk.Core.Enums;

namespace HelpDesk.Core.Interfaces;

public interface ITicketRepository
{
    Task<Ticket?> GetByIdAsync(int id);
    Task<IEnumerable<Ticket>> GetAllAsync();
    Task<int> CreateAsync(Ticket ticket);
    Task UpdateAsync(Ticket ticket);
    Task ChangeStatusWithHistoryAsync(int ticketId, Status newStatus, TicketStatusHistory historyEntry);
}

public interface IEmployeeRepository
{
    Task<Employee?> GetByIdAsync(int id);
    Task<IEnumerable<Employee>> GetActiveAsync();
    Task SoftDeleteAsync(int id);
}

public interface IEquipmentRepository
{
    Task<Equipment?> GetByIdAsync(int id);
    Task<IEnumerable<Equipment>> GetActiveAsync();
}
