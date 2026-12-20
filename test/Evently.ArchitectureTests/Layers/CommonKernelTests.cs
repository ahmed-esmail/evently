using System.Reflection;
using Evently.ArchitectureTests.Abstractions;
using Evently.Common.Application;
using Evently.Common.Domain;
using Evently.Common.Infrastructure;
using Evently.Common.Presentation.Endpoints;
using NetArchTest.Rules;

namespace Evently.ArchitectureTests.Layers;

public sealed class CommonKernelTests : BaseTest
{
    private static readonly Assembly CommonDomainAssembly = typeof(Entity).Assembly;
    private static readonly Assembly CommonApplicationAssembly = typeof(ApplicationConfiguration).Assembly;
    private static readonly Assembly CommonInfrastructureAssembly = typeof(InfrastructureConfiguration).Assembly;
    private static readonly Assembly CommonPresentationAssembly = typeof(IEndpoint).Assembly;

    [Fact]
    public void CommonKernel_ShouldNotHaveDependencyOn_AnyBusinessModule()
    {
        string[] businessModules =
        [
            UsersNamespace,
            EventsNamespace,
            TicketingNamespace,
            AttendanceNamespace,
            AuditNamespace
        ];

        List<Assembly> commonAssemblies =
        [
            CommonDomainAssembly,
            CommonApplicationAssembly,
            CommonInfrastructureAssembly,
            CommonPresentationAssembly
        ];

        Types.InAssemblies(commonAssemblies)
            .Should()
            .NotHaveDependencyOnAny(businessModules)
            .GetResult()
            .ShouldBeSuccessful();
    }

    [Fact]
    public void CommonDomain_ShouldNotHaveDependencyOn_OtherCommonLayers()
    {
        string[] higherLayers =
        [
            CommonApplicationAssembly.GetName().Name!,
            CommonInfrastructureAssembly.GetName().Name!,
            CommonPresentationAssembly.GetName().Name!
        ];

        Types.InAssembly(CommonDomainAssembly)
            .Should()
            .NotHaveDependencyOnAny(higherLayers)
            .GetResult()
            .ShouldBeSuccessful();
    }

    [Fact]
    public void CommonApplication_ShouldNotHaveDependencyOn_InfrastructureOrPresentation()
    {
        string[] outerLayers =
        [
            CommonInfrastructureAssembly.GetName().Name!,
            CommonPresentationAssembly.GetName().Name!
        ];

        Types.InAssembly(CommonApplicationAssembly)
            .Should()
            .NotHaveDependencyOnAny(outerLayers)
            .GetResult()
            .ShouldBeSuccessful();
    }

    [Fact]
    public void AllModuleEndpoints_ShouldBeSealed()
    {
        Assembly[] presentationAssemblies =
        [
            Modules.Users.Presentation.AssemblyReference.Assembly,
            Modules.Events.Presentation.AssemblyReference.Assembly,
            Modules.Ticketing.Presentation.AssemblyReference.Assembly,
            Modules.Attendance.Presentation.AssemblyReference.Assembly,
            Modules.Audit.Presentation.AssemblyReference.Assembly
        ];

        Types.InAssemblies(presentationAssemblies)
            .That()
            .ImplementInterface(typeof(IEndpoint))
            .Should()
            .BeSealed()
            .GetResult()
            .ShouldBeSuccessful();
    }
}
