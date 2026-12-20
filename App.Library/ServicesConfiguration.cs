using App.Library.Utility;
using App.Library.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using NLog;
using NLog.Config;
using NLog.Extensions.Logging;

using System;
using System.IO;

namespace App.Library
{
    public static class ServicesConfiguration
    {
        /// <summary>
        /// The folder with the log files of the current user
        /// </summary>
        public static string LogDirectory => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Settings.Settings.ApplicationName);

        public static ServiceProvider ConfigureServices() { 
            var configuration = getNLogConfiguration();
            var services = new ServiceCollection();

            services.AddSingleton<MainWindow>();
            services.AddSingleton<MainViewModel>();
            services.AddLogging(builder =>
            {
                // NLog decides what is written, so everything is handed to it
                builder.SetMinimumLevel(Microsoft.Extensions.Logging.LogLevel.Trace);
                builder.AddNLog(configuration);
            });

            var serviceProvider = services.BuildServiceProvider();
            AppLog.Initialize(serviceProvider.GetRequiredService<Microsoft.Extensions.Logging.ILoggerFactory>());
            AppLog.LogStart();

            return serviceProvider;
        }
        private static LoggingConfiguration getNLogConfiguration()
        {
            var config = new NLog.Config.LoggingConfiguration();

            // Targets where to log to: File and Console
            var logfile = new NLog.Targets.FileTarget("logfile") { FileName = $"${{specialfolder:folder=LocalApplicationData}}/{Settings.Settings.ApplicationName}/{Settings.Settings.ApplicationName}-${{shortdate}}.log", MaxArchiveFiles = 14, KeepFileOpen = false };
#if DEBUG
            var logconsole = new NLog.Targets.ConsoleTarget("logconsole");
#endif

            // Rules for mapping loggers to targets            
#if DEBUG
            config.AddRule(NLog.LogLevel.Info, NLog.LogLevel.Fatal, logconsole);
#endif
            // The administrator can ask for every step with the VerboseLogging setting
            config.AddRule(Policy.VerboseLogging ? NLog.LogLevel.Debug : NLog.LogLevel.Info, NLog.LogLevel.Fatal, logfile);

            // Problems also go to the Windows event log, where they can be read remotely.
            // Only when the event source is registered, which the .msi does.
            if (WindowsEventLogTarget.IsSourceRegistered(Settings.Settings.ApplicationName))
            {
                config.AddRule(NLog.LogLevel.Warn, NLog.LogLevel.Fatal, new WindowsEventLogTarget(Settings.Settings.ApplicationName));
            }

            return config;
        }
    }
}
