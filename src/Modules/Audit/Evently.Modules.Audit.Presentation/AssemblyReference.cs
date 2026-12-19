using System.Reflection;

namespace Evently.Modules.Audit.Presentation;

public static class AssemblyReference
{
    public static readonly Assembly Assembly = typeof(AssemblyReference).Assembly;
}
