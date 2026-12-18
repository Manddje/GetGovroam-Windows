using EduRoam.Connect;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace App.Library.Utility;

/// <summary>
/// Logging for code that does not get a logger injected, like commands and static helpers.
/// </summary>
public static class AppLog
{
    public static ILogger Logger { get; private set; } = NullLogger.Instance;

    public static void Initialize(ILoggerFactory loggerFactory)
    {
        Logger = loggerFactory.CreateLogger("App");
        ConnectLog.Logger = loggerFactory.CreateLogger("Connect");
    }
}
