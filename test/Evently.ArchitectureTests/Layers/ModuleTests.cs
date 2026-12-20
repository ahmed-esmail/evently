using System.Reflection;
using Evently.ArchitectureTests.Abstractions;
using Evently.Common.Application.EventBus;
using Evently.Modules.Attendance.Domain.Attendees;
using Evently.Modules.Attendance.Infrastructure;
using Evently.Modules.Audit.Domain.Streams;
using Evently.Modules.Audit.Infrastructure;
using Evently.Modules.Events.Domain.TicketTypes;
using Evently.Modules.Events.Infrastructure;
using Evently.Modules.Ticketing.Domain.Orders;
using Evently.Modules.Ticketing.Infrastructure;
using Evently.Modules.Users.Domain.Users;
using Evently.Modules.Users.Infrastructure;
using NetArchTest.Rules;

namespace Evently.ArchitectureTests.Layers;

public class ModuleTests : BaseTest
{
    [Fact]
    public void UsersModule_ShouldNotHaveDependencyOn_AnyOtherModule()
    {
        string[] forbiddenNamespaces =
        [
            .. ModuleInternalNamespaces(EventsNamespace),
            .. ModuleInternalNamespaces(TicketingNamespace),
            .. ModuleInternalNamespaces(AttendanceNamespace),
            .. ModuleInternalNamespaces(AuditNamespace)
        ];

        List<Assembly> usersAssemblies =
        [
            typeof(User).Assembly,
            Modules.Users.Application.AssemblyReference.Assembly,
            Modules.Users.Presentation.AssemblyReference.Assembly,
            typeof(UsersModule).Assembly
        ];

        Types.InAssemblies(usersAssemblies)
            .Should()
            .NotHaveDependencyOnAny(forbiddenNamespaces)
            .GetResult()
            .ShouldBeSuccessful();
    }

    [Fact]
    public void EventsModule_ShouldNotHaveDependencyOn_AnyOtherModule()
    {
        string[] forbiddenNamespaces =
        [
            .. ModuleInternalNamespaces(UsersNamespace),
            .. ModuleInternalNamespaces(TicketingNamespace),
            .. ModuleInternalNamespaces(AttendanceNamespace),
            .. ModuleInternalNamespaces(AuditNamespace)
        ];

        List<Assembly> eventsAssemblies =
        [
            typeof(TicketType).Assembly,
            Modules.Events.Application.AssemblyReference.Assembly,
            Modules.Events.Presentation.AssemblyReference.Assembly,
            typeof(EventsModule).Assembly
        ];

        Types.InAssemblies(eventsAssemblies)
            .Should()
            .NotHaveDependencyOnAny(forbiddenNamespaces)
            .GetResult()
            .ShouldBeSuccessful();
    }

    [Fact]
    public void TicketingModule_ShouldNotHaveDependencyOn_AnyOtherModule()
    {
        string[] forbiddenNamespaces =
        [
            .. ModuleInternalNamespaces(UsersNamespace),
            .. ModuleInternalNamespaces(EventsNamespace),
            .. ModuleInternalNamespaces(AttendanceNamespace),
            .. ModuleInternalNamespaces(AuditNamespace)
        ];

        List<Assembly> ticketingAssemblies =
        [
            typeof(Order).Assembly,
            Modules.Ticketing.Application.AssemblyReference.Assembly,
            Modules.Ticketing.Presentation.AssemblyReference.Assembly,
            typeof(TicketingModule).Assembly
        ];

        Types.InAssemblies(ticketingAssemblies)
            .Should()
            .NotHaveDependencyOnAny(forbiddenNamespaces)
            .GetResult()
            .ShouldBeSuccessful();
    }

    [Fact]
    public void AttendanceModule_ShouldNotHaveDependencyOn_AnyOtherModule()
    {
        string[] forbiddenNamespaces =
        [
            .. ModuleInternalNamespaces(UsersNamespace),
            .. ModuleInternalNamespaces(EventsNamespace),
            .. ModuleInternalNamespaces(TicketingNamespace),
            .. ModuleInternalNamespaces(AuditNamespace)
        ];

        List<Assembly> attendanceAssemblies =
        [
            typeof(Attendee).Assembly,
            Modules.Attendance.Application.AssemblyReference.Assembly,
            Modules.Attendance.Presentation.AssemblyReference.Assembly,
            typeof(AttendanceModule).Assembly
        ];

        Types.InAssemblies(attendanceAssemblies)
            .Should()
            .NotHaveDependencyOnAny(forbiddenNamespaces)
            .GetResult()
            .ShouldBeSuccessful();
    }

    [Fact]
    public void AuditModule_ShouldNotHaveDependencyOn_AnyOtherModule()
    {
        string[] forbiddenNamespaces =
        [
            .. ModuleInternalNamespaces(UsersNamespace),
            .. ModuleInternalNamespaces(EventsNamespace),
            .. ModuleInternalNamespaces(TicketingNamespace),
            .. ModuleInternalNamespaces(AttendanceNamespace)
        ];

        List<Assembly> auditAssemblies =
        [
            typeof(StoredEvent).Assembly,
            Modules.Audit.Application.AssemblyReference.Assembly,
            Modules.Audit.Presentation.AssemblyReference.Assembly,
            typeof(AuditModule).Assembly
        ];

        Types.InAssemblies(auditAssemblies)
            .Should()
            .NotHaveDependencyOnAny(forbiddenNamespaces)
            .GetResult()
            .ShouldBeSuccessful();
    }
}
