using System.Net;
using System.Net.Http;

namespace EduRoam.Connect.Exceptions
{
    /// <summary>
    /// The server answered, with an error. Unlike a server that could not be reached,
    /// trying again later does not help for a refusal (400, 401, 403).
    /// </summary>
    public class HttpStatusException : HttpRequestException
    {
        public HttpStatusException(HttpStatusCode statusCode, string message) : base(message)
        {
            this.StatusCode = statusCode;
        }

        public HttpStatusCode StatusCode { get; }

        /// <summary>
        /// The server refuses what was sent (for example a refresh token that is revoked or expired)
        /// </summary>
        public bool IsRefusal =>
            this.StatusCode == HttpStatusCode.BadRequest
            || this.StatusCode == HttpStatusCode.Unauthorized
            || this.StatusCode == HttpStatusCode.Forbidden;
    }
}
