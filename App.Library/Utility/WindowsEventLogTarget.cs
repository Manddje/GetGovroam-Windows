using Microsoft.Win32;

using NLog;
using NLog.Targets;

using System;
using System.Diagnostics;

namespace App.Library.Utility;

/// <summary>
/// Writes warnings and errors to the Application log of Windows, with the application as source.
/// The event id tells the kind of event: 1000 information, 2000 warning, 3000 error.
/// </summary>
internal sealed class WindowsEventLogTarget : TargetWithLayout
{
    public const string LogName = "Application";

    public const int InformationEventId = 1000;
    public const int WarningEventId = 2000;
    public const int ErrorEventId = 3000;

    // Windows refuses longer messages
    private const int MaxMessageLength = 30000;

    private readonly string source;
    private bool failed;

    public WindowsEventLogTarget(string source)
    {
        this.Name = "eventlog";
        this.source = source;
        this.Layout = "${logger}: ${message}${onexception:${newline}${exception:format=tostring}}";
    }

    /// <summary>
    /// An event source can only be registered by an administrator, which the installer (.msi) does.
    /// Writing with a source that is not registered fails for a normal user, so the registration is checked first.
    /// </summary>
    public static bool IsSourceRegistered(string source)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\EventLog\{LogName}\{source}");
            return key != null;
        }
        catch (Exception e) when (e is System.Security.SecurityException || e is UnauthorizedAccessException || e is System.IO.IOException)
        {
            return false;
        }
    }

    protected override void Write(LogEventInfo logEvent)
    {
        if (this.failed)
        {
            return;
        }

        var message = this.RenderLogEvent(this.Layout, logEvent);
        if (message.Length > MaxMessageLength)
        {
            message = message.Substring(0, MaxMessageLength) + "...";
        }

        var (type, eventId) =
            logEvent.Level >= LogLevel.Error ? (EventLogEntryType.Error, ErrorEventId)
            : logEvent.Level >= LogLevel.Warn ? (EventLogEntryType.Warning, WarningEventId)
            : (EventLogEntryType.Information, InformationEventId);

        try
        {
            EventLog.WriteEntry(this.source, message, type, eventId);
        }
        catch (Exception e) when (e is System.Security.SecurityException || e is InvalidOperationException || e is System.ComponentModel.Win32Exception || e is ArgumentException)
        {
            // The log file still has everything. Do not try again for every line.
            this.failed = true;
            NLog.Common.InternalLogger.Warn(e, "Cannot write to the Windows event log");
        }
    }
}
