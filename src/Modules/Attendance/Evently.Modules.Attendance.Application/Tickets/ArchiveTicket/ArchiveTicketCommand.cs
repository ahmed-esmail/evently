using Evently.Common.Application.Messaging;

namespace Evently.Modules.Attendance.Application.Tickets.ArchiveTicket;

public sealed record ArchiveTicketCommand(Guid TicketId) : ICommand;
