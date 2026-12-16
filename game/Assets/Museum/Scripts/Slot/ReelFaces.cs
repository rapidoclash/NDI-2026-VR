using System.Collections.Generic;
using System.Linq;
using Museum.Data;

namespace Museum.Slot
{
    /// <summary>
    /// Builds the ordered list of themed rooms that appear on the slot machine reels.
    /// </summary>
    public static class ReelFaces
    {
        /// <summary>Minimum number of faces on a drum (rooms repeated until at least this many).</summary>
        public const int MinFaces = 8;

        /// <summary>Returns rooms of kind "theme" in data order (the order in museum.json).</summary>
        public static IReadOnlyList<Room> Themed(MuseumContent content)
        {
            return content.Rooms.Where(r => r.Kind == "theme").ToList();
        }

        /// <summary>
        /// Returns the themed rooms repeated whole until the list has at least <see cref="MinFaces"/> entries.
        /// Throws <see cref="MuseumDataException"/> when there are no themed rooms.
        /// </summary>
        public static IReadOnlyList<Room> From(MuseumContent content)
        {
            var themed = Themed(content);
            if (themed.Count == 0)
                throw new MuseumDataException("no themed room for the slot machine");

            var result = new List<Room>(themed);
            while (result.Count < MinFaces)
            {
                result.AddRange(themed);
            }
            return result;
        }
    }
}
