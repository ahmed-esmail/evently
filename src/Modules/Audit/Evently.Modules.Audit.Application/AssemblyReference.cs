using System.Reflection;

namespace Evently.Modules.Audit.Application;

public static class AssemblyReference
{
    public static readonly Assembly Assembly = typeof(AssemblyReference).Assembly;
}
