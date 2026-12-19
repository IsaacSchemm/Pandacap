namespace Pandacap.Configuration
{
    public static class DeploymentInformation
    {
        private static string? _uiHostname = null;
        private static string? _activityPubHostname = null;
        private static string? _imageHostname = null;
        private static string? _username = null;

        /// <summary>
        /// The host / domain name used by Pandacap for ActivityPub objects.
        /// </summary>
        public static string ActivityPubHostname
        {
            get
            {
                return _activityPubHostname ?? throw new Exception("ActivityPubHostname not defined");
            }
            set
            {
                _activityPubHostname ??= value;
                if (_activityPubHostname != value)
                    throw new Exception("ActivityPubHostname defined more than once with different values");
            }
        }

        /// <summary>
        /// The host / domain name that images on old posts are served from, to avoid excess traffic on the main server.
        /// </summary>
        public static string ImageHostname
        {
            get
            {
                return _imageHostname ?? throw new Exception("ImageHostname not defined");
            }
            set
            {
                _imageHostname ??= value;
                if (_imageHostname != value)
                    throw new Exception("ImageHostname defined more than once with different values");
            }
        }

        /// <summary>
        /// The host / domain name used by Pandacap for its UI.
        /// </summary>
        public static string UIHostname
        {
            get
            {
                return _uiHostname ?? throw new Exception("UIHostname not defined");
            }
            set
            {
                _uiHostname ??= value;
                if (_uiHostname != value)
                    throw new Exception("UIHostname defined more than once with different values");
            }
        }

        /// <summary>
        /// The displayed handle of the Pandacap instance owner.
        /// </summary>
        public static string Username
        {
            get
            {
                return _username ?? throw new Exception("Username not defined");
            }
            set
            {
                _username ??= value;
                if (_username != value)
                    throw new Exception("Username defined more than once with different values");
            }
        }
    }
}
