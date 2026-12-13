using FluentAssertions;
using HelpDesk.Core.Entities;
using HelpDesk.Core.Enums;
using HelpDesk.Core.Exceptions;
using HelpDesk.Core.Interfaces;
using HelpDesk.Core.Services;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Xunit;

namespace HelpDesk.Tests.Unit;

public class FakeTicketRepository : ITicketRepository
{
    public List<Ticket> Storage { get; } = new();
    public List<TicketStatusHistory> HistoryStorage { get; } = new();

    public Task<Ticket?> GetByIdAsync(int id) =>
        Task.FromResult(Storage.FirstOrDefault(t => t.Id == id));

    public Task<IEnumerable<Ticket>> GetAllAsync() =>
        Task.FromResult<IEnumerable<Ticket>>(Storage);

    public Task<int> CreateAsync(Ticket ticket)
    {
        ticket.Id = Storage.Count + 1;
        Storage.Add(ticket);
        return Task.FromResult(ticket.Id);
    }

    public Task UpdateAsync(Ticket ticket) => Task.CompletedTask;

    public Task ChangeStatusWithHistoryAsync(int ticketId, Status newStatus, TicketStatusHistory historyEntry)
    {
        var ticket = Storage.FirstOrDefault(t => t.Id == ticketId);
        if (ticket != null) ticket.Status = newStatus;
        HistoryStorage.Add(historyEntry);
        return Task.CompletedTask;
    }
}

public class FakeEmployeeRepository : IEmployeeRepository
{
    public List<Employee> Storage { get; } = new();

    public Task<Employee?> GetByIdAsync(int id) =>
        Task.FromResult(Storage.FirstOrDefault(e => e.Id == id && !e.IsDeleted));

    public Task<IEnumerable<Employee>> GetActiveAsync() =>
        Task.FromResult<IEnumerable<Employee>>(Storage.Where(e => !e.IsDeleted));

    public Task SoftDeleteAsync(int id)
    {
        var emp = Storage.FirstOrDefault(e => e.Id == id);
        if (emp != null) emp.IsDeleted = true;
        return Task.CompletedTask;
    }
}

public class FakeEquipmentRepository : IEquipmentRepository
{
    public List<Equipment> Storage { get; } = new();

    public Task<Equipment?> GetByIdAsync(int id) =>
        Task.FromResult(Storage.FirstOrDefault(eq => eq.Id == id && !eq.IsDeleted));

    public Task<IEnumerable<Equipment>> GetActiveAsync() =>
        Task.FromResult<IEnumerable<Equipment>>(Storage.Where(eq => !eq.IsDeleted));
}
public class SlaCalculatorTests
{
    [Theory]
    [InlineData(Priority.Low, 72)]
    [InlineData(Priority.Normal, 24)]
    [InlineData(Priority.High, 8)]
    [InlineData(Priority.Critical, 4)]
    public void CalculateSlaDeadline_KnownPriority_ReturnsCreatedAtPlusExpectedHours(
        Priority priority, int expectedHours)
    {
        var createdAt = new DateTimeOffset(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);
        var sut = new SlaCalculator();

        var deadline = sut.CalculateSlaDeadline(createdAt, priority);

        deadline.Should().Be(createdAt.AddHours(expectedHours));
    }

    [Theory]
    [InlineData(239, false)] 
    [InlineData(240, false)] 
    [InlineData(241, true)]  
    public void IsOverdue_CriticalPriorityBoundaryMinutes_ReturnsExpectedFlag(
        int elapsedMinutes, bool expectedIsOverdue)
    {

        var createdAt = new DateTimeOffset(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);
        var currentTime = createdAt.AddMinutes(elapsedMinutes);
        var sut = new SlaCalculator();

        var isOverdue = sut.IsOverdue(createdAt, Priority.Critical, Status.InProgress, currentTime);

       
        isOverdue.Should().Be(expectedIsOverdue);
    }

    [Fact]
    public void CalculateSlaDeadline_UnknownPriority_ThrowsArgumentOutOfRangeException()
    {
        // Arrange
        var createdAt = new DateTimeOffset(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);
        var sut = new SlaCalculator();

        // Act
        Action act = () => sut.CalculateSlaDeadline(createdAt, (Priority)999);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>().WithMessage("*priority*");
    }
}

public class StatusTransitionValidatorTests
{
    [Theory]
    [InlineData(Status.New, Status.InProgress)]
    [InlineData(Status.New, Status.Cancelled)]
    [InlineData(Status.InProgress, Status.Resolved)]
    [InlineData(Status.InProgress, Status.Cancelled)]
    [InlineData(Status.Resolved, Status.Closed)]
    public void IsTransitionAllowed_ValidTransition_ReturnsTrue(Status from, Status to)
    {
        var sut = new StatusTransitionValidator();

        var result = sut.IsTransitionAllowed(from, to);

        result.Should().BeTrue();
    }

    public static IEnumerable<object[]> InvalidTransitions => new[]
    {
        new object[] { Status.New, Status.Resolved },
        new object[] { Status.New, Status.Closed },
        new object[] { Status.InProgress, Status.New },
        new object[] { Status.InProgress, Status.Closed },
        new object[] { Status.Resolved, Status.New },
        new object[] { Status.Resolved, Status.InProgress },
        new object[] { Status.Resolved, Status.Cancelled },
        new object[] { Status.Closed, Status.New },
        new object[] { Status.Closed, Status.InProgress },
        new object[] { Status.Closed, Status.Resolved },
        new object[] { Status.Closed, Status.Cancelled },
        new object[] { Status.Cancelled, Status.New },
        new object[] { Status.Cancelled, Status.InProgress },
        new object[] { Status.Cancelled, Status.Resolved },
        new object[] { Status.Cancelled, Status.Closed }
    };

    [Theory]
    [MemberData(nameof(InvalidTransitions))]
    public void IsTransitionAllowed_InvalidTransition_ReturnsFalse(Status from, Status to)
    {
        var sut = new StatusTransitionValidator();

        var result = sut.IsTransitionAllowed(from, to);

        result.Should().BeFalse();
    }
}

public class TicketServiceTests
{
    private static TicketService CreateSut(
        FakeTicketRepository? ticketRepo = null,
        FakeEmployeeRepository? empRepo = null,
        FakeEquipmentRepository? eqRepo = null)
    {
        return new TicketService(
            ticketRepo ?? new FakeTicketRepository(),
            empRepo ?? new FakeEmployeeRepository(),
            eqRepo ?? new FakeEquipmentRepository(),
            new StatusTransitionValidator(),
            new SlaCalculator());
    }

    [Fact]
    public async Task CreateTicketAsync_ValidData_SavesTicketWithNewStatus()
    {
        var ticketRepo = new FakeTicketRepository();
        var empRepo = new FakeEmployeeRepository();
        var eqRepo = new FakeEquipmentRepository();
        empRepo.Storage.Add(new Employee { Id = 1, FullName = "Иванов И.И." });
        eqRepo.Storage.Add(new Equipment { Id = 1, InventoryNumber = "INV-001" });
        var sut = CreateSut(ticketRepo, empRepo, eqRepo);
        var ticket = new Ticket
        {
            AuthorId = 1,
            EquipmentId = 1,
            Title = "Замена картриджа",
            Description = "Закончился тонер",
            Priority = Priority.Normal
        };

        var createdId = await sut.CreateTicketAsync(ticket);

        createdId.Should().Be(1);
    }

    [Fact]
    public async Task CreateTicketAsync_EmptyTitle_ThrowsDomainExceptionWithTitleMessage()
    {
        var sut = CreateSut();
        var ticket = new Ticket { Title = "   ", Priority = Priority.Normal };

        Func<Task> act = () => sut.CreateTicketAsync(ticket);

        await act.Should().ThrowAsync<DomainException>().WithMessage("*Title*");
    }

    [Fact]
    public async Task CreateTicketAsync_DescriptionExceeds2000Chars_ThrowsDomainException()
    {
        var sut = CreateSut();
        var ticket = new Ticket
        {
            Title = "Валидный заголовок",
            Description = new string('X', 2001),
            Priority = Priority.Low
        };

        Func<Task> act = () => sut.CreateTicketAsync(ticket);

        await act.Should().ThrowAsync<DomainException>().WithMessage("*2000*");
    }

    [Fact]
    public async Task CreateTicketAsync_UnknownPriority_ThrowsDomainException()
    {
        var sut = CreateSut();
        var ticket = new Ticket
        {
            Title = "Валидный заголовок",
            Priority = (Priority)777
        };


        Func<Task> act = () => sut.CreateTicketAsync(ticket);

        await act.Should().ThrowAsync<DomainException>().WithMessage("*Priority*");
    }

    [Fact]
    public async Task ChangeStatusAsync_ClosedToNew_ThrowsDomainException()
    {
        var ticketRepo = new FakeTicketRepository();
        ticketRepo.Storage.Add(new Ticket { Id = 1, Status = Status.Closed });
        var sut = CreateSut(ticketRepo);

  
        Func<Task> act = () => sut.ChangeStatusAsync(1, Status.New, changedByEmployeeId: 1);

   
        await act.Should().ThrowAsync<DomainException>().WithMessage("*Недопустимый переход*");
    }

    [Fact]
    public async Task SoftDeleteEmployeeAsync_EmployeeHasActiveTickets_ThrowsDomainException()
    {
        
        var ticketRepo = new FakeTicketRepository();
        var empRepo = new FakeEmployeeRepository();
        empRepo.Storage.Add(new Employee { Id = 2, FullName = "Сидоров С.С." });
        ticketRepo.Storage.Add(new Ticket { Id = 10, AssigneeId = 2, Status = Status.InProgress });
        var sut = CreateSut(ticketRepo, empRepo);
     
        Func<Task> act = () => sut.SoftDeleteEmployeeAsync(2);
     
        await act.Should().ThrowAsync<DomainException>().WithMessage("*незакрытые заявки*");
    }
    [Fact]
    public async Task SoftDeleteEmployeeAsync_NoActiveTickets_SetsIsDeletedTrue()
    {
    
        var ticketRepo = new FakeTicketRepository();
        var empRepo = new FakeEmployeeRepository();
        var employee = new Employee { Id = 3, FullName = "Петров П.П.", IsDeleted = false };
        empRepo.Storage.Add(employee);
        ticketRepo.Storage.Add(new Ticket { Id = 11, AssigneeId = 3, Status = Status.Closed });
        var sut = CreateSut(ticketRepo, empRepo);
       
        await sut.SoftDeleteEmployeeAsync(3);
       
        employee.IsDeleted.Should().BeTrue();
    }
}