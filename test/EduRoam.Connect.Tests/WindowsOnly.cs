using System.Runtime.InteropServices;

using Xunit;

namespace EduRoam.Connect.Tests;

/// <summary>
/// For tests of code that uses Windows itself (certificate store, WMI). They are skipped elsewhere.
/// </summary>
public sealed class WindowsFactAttribute : FactAttribute
{
    public WindowsFactAttribute()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            this.Skip = "Needs Windows";
        }
    }
}

/// <inheritdoc cref="WindowsFactAttribute"/>
public sealed class WindowsTheoryAttribute : TheoryAttribute
{
    public WindowsTheoryAttribute()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            this.Skip = "Needs Windows";
        }
    }
}
