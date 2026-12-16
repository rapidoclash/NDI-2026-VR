namespace Museum.Live
{
    /// <summary>
    /// The French copy that shows the visit code, so the player can give it to their own AI assistant connected to the
    /// museum's MCP server. Mirrors the site's help popover (src/ui/visit-code.ts).
    /// </summary>
    public static class VisitCodeText
    {
        public const string Offline = "Serveur du musée injoignable";
        public const string Title = "Pilotez votre visite depuis votre IA";
        public const string Intro = "Branchez le serveur MCP du musée à votre assistant IA (Claude, ChatGPT, Cursor…), " +
                                    "puis donnez-lui votre code de visite : il pourra vous guider en direct, vous emmener " +
                                    "devant une exposition et en ouvrir la fiche.";

        public static string McpUrl(string serverUrl) => $"{serverUrl.TrimEnd('/')}/mcp";

        /// <summary>One line: the code when the visit is live, else <see cref="Offline"/>.</summary>
        public static string Chip(bool online, string code) =>
            online && !string.IsNullOrEmpty(code) ? $"Code de visite : {code}" : Offline;

        /// <summary>
        /// The hall sign, set like a museum wayfinding sign (TextMeshPro rich text): the title, the explanation,
        /// then small-capital labels over the code (large, letterspaced) and the MCP address, and the example
        /// sentence in italics.
        /// </summary>
        public static string Panel(bool online, string code, string serverUrl)
        {
            var live = online && !string.IsNullOrEmpty(code);
            var codeLine = live ? $"<size=175%><b><cspace=0.08em><noparse>{code}</noparse></cspace></b></size>" : Offline;
            var text = $"<b><size=125%>{Title}</size></b>\n\n{Intro}\n\n" +
                       $"{Label("Code de visite")}\n{codeLine}\n\n" +
                       $"{Label("Serveur MCP")}\n<noparse>{McpUrl(serverUrl)}</noparse>";
            if (live)
                text += $"\n\n<i>Essayez : « Mon code de visite est {code}. " +
                        "Emmène-moi voir l'exposition la plus ancienne du musée. »</i>";
            return text;
        }

        /// <summary>A small-capital label, quieter than the text it introduces.</summary>
        static string Label(string name) =>
            $"<alpha=#A8><size=72%><cspace=0.14em>{name.ToUpperInvariant()}</cspace></size><alpha=#FF>";
    }
}
