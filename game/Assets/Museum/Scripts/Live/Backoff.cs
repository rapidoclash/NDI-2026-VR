namespace Museum.Live
{
    /// <summary>Retry delay after a failed connection, as the site: 2 s, doubled up to 30 s.</summary>
    public static class Backoff
    {
        public const float First = 2f, Max = 30f;

        public static float Next(float previous) => previous <= 0f ? First : System.Math.Min(previous * 2f, Max);
    }
}
