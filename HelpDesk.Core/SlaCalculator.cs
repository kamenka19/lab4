using HelpDesk.Core.Enums;

namespace HelpDesk.Core.Services;

public class SlaCalculator
{
    public DateTimeOffset CalculateSlaDeadline(DateTimeOffset createdAt, Priority priority)
    {
        return priority switch
        {
            Priority.Critical => createdAt.AddHours(4), 
            Priority.High => createdAt.AddHours(8),
            Priority.Normal => createdAt.AddHours(24),
            Priority.Low => createdAt.AddHours(72),
            _ => throw new ArgumentOutOfRangeException(nameof(priority), priority, "Неизвестный приоритет")
        };
    }



    public bool IsOverdue(DateTimeOffset createdAt, Priority priority, Status currentStatus, DateTimeOffset currentTimeUtc)
    {
        if (currentStatus is Status.Resolved or Status.Closed or Status.Cancelled)
            return false;

        var deadline = CalculateSlaDeadline(createdAt, priority);
        return currentTimeUtc > deadline;
    }
}
