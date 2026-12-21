using System;
using System.Runtime.Serialization;

namespace EduRoam.Connect.Exceptions
{
    [Serializable]
    public class EduroamAppUserException : Exception
    {
        public string UserFacingMessage { get; }

        public EduroamAppUserException(string message, string? userFacingMessage = null) : base(message)
        {
#if DEBUG
            this.UserFacingMessage = userFacingMessage ?? ("NON-USER-FACING-MESSAGE: " + message);
#else
			this.UserFacingMessage = userFacingMessage ?? "NO REASON PROVIDED"; // TODO: rethink this strategy...
#endif
        }

        protected EduroamAppUserException(SerializationInfo serializationInfo, StreamingContext streamingContext) : base(serializationInfo, streamingContext)
        {
            // The user facing message does not travel with a serialized exception
            this.UserFacingMessage = this.Message;
        }
    }
}

