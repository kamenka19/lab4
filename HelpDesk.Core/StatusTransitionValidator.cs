using HelpDesk.Core.Enums;

namespace HelpDesk.Core.Services;

public class StatusTransitionValidator
{
    public bool IsTransitionAllowed(Status from, Status to)
    {
        return (from, to) switch
        {
            (Status.New, Status.InProgress) => true,
            (Status.New, Status.Cancelled) => true,
            (Status.InProgress, Status.Resolved) => true,
            (Status.InProgress, Status.Cancelled) => true,
            (Status.Resolved, Status.Closed) => true,
            _ => false
        };
    }
}
