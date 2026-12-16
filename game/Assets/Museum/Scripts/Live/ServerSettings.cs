namespace Museum.Live
{
    /// <summary>
    /// The museum server's base URL. The build holds no AI key or model address: only this URL,
    /// <see cref="DefaultUrl"/> unless the command line gives <c>-museum-server=&lt;url&gt;</c>.
    /// </summary>
    public static class ServerSettings
    {
        public const string DefaultUrl = "http://localhost:3000";
        const string Argument = "-museum-server=";

        public static string Url(string[] args)
        {
            foreach (var a in args)
                if (a.StartsWith(Argument) && a.Length > Argument.Length)
                    return a.Substring(Argument.Length).TrimEnd('/');
            return DefaultUrl;
        }

        /// <summary>The URL of this run (command line of the player or the editor).</summary>
        public static string Current => Url(System.Environment.GetCommandLineArgs());
    }
}
