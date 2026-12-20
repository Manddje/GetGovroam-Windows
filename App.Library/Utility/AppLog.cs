using EduRoam.Connect;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using System;
using System.Linq;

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

    /// <summary>
    /// The first line of every run: what is running, how it was started and with which settings of the administrator.
    /// Without this a log line cannot be related to a version or a setting.
    /// </summary>
    public static void LogStart()
    {
        try
        {
            var arguments = Environment.GetCommandLineArgs().Skip(1).ToArray();
            var settings = Policy.Names
                .Select(name => (name, value: Policy.GetLocations(name).Select(location => location.Value).FirstOrDefault()))
                .Where(setting => setting.value != null)
                .Select(setting => $"{setting.name}={setting.value}")
                .ToArray();

            Logger.LogInformation(
                "{Application} {Version} started from {Path}, arguments: {Arguments}, settings of the administrator: {Settings}, {Windows}",
                Settings.Settings.ApplicationName,
                DiagnosticsReport.ApplicationVersion,
                DiagnosticsReport.ApplicationPath,
                arguments.Length == 0 ? "none" : string.Join(" ", arguments),
                settings.Length == 0 ? "none" : string.Join(", ", settings),
                DiagnosticsReport.WindowsVersion);
        }
        catch (Exception e)
        {
            // Never let the application fail on a log line
            Logger.LogWarning(e, "Cannot describe how the application was started");
        }
    }
}
