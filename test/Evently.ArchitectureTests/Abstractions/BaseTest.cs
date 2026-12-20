namespace Evently.ArchitectureTests.Abstractions;

public abstract class BaseTest
{
    protected const string UsersNamespace = "Evently.Modules.Users";
    protected const string UsersIntegrationEventsNamespace = "Evently.Modules.Users.IntegrationEvents";

    protected const string EventsNamespace = "Evently.Modules.Events";
    protected const string EventsIntegrationEventsNamespace = "Evently.Modules.Events.IntegrationEvents";

    protected const string TicketingNamespace = "Evently.Modules.Ticketing";
    protected const string TicketingIntegrationEventsNamespace = "Evently.Modules.Ticketing.IntegrationEvents";

    protected const string AttendanceNamespace = "Evently.Modules.Attendance";
    protected const string AttendanceIntegrationEventsNamespace = "Evently.Modules.Attendance.IntegrationEvents";

    protected const string AuditNamespace = "Evently.Modules.Audit";
    protected const string AuditIntegrationEventsNamespace = "Evently.Modules.Audit.IntegrationEvents";

    protected static string[] ModuleInternalNamespaces(string moduleNamespace) =>
    [
        $"{moduleNamespace}.Domain",
        $"{moduleNamespace}.Application",
        $"{moduleNamespace}.Infrastructure",
        $"{moduleNamespace}.Presentation"
    ];
}
