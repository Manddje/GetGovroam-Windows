using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace EduRoam.Connect
{
    /// <summary>
    /// Where this library reports what happens in the background.
    /// The application sets the logger; without one, nothing is logged.
    /// </summary>
    public static class ConnectLog
    {
        public static ILogger Logger { get; set; } = NullLogger.Instance;
    }
}
