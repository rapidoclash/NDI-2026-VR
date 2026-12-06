using Museum.Data;
using Museum.World;
using UnityEngine;

namespace Museum.Sheets
{
    /// <summary>What an exhibit sheet shows, as on the site (src/ui/sheet.ts). Never the source.</summary>
    public sealed class SheetModel
    {
        public const string AnecdoteHeading = "Le saviez-vous ?";

        public string ItemId { get; }
        public string RoomName { get; }
        public Color RoomColor { get; }
        public string Year { get; }
        public string Title { get; }
        public string Authors { get; }
        public string Summary { get; }
        public string AnecdoteTitle { get; }
        public string Anecdote { get; }
        /// <summary>Resources path of the picture, or null: the sheet then shows the year large.</summary>
        public string ImagePath { get; }

        public SheetModel(string itemId, string roomName, Color roomColor, string year, string title, string authors,
                          string summary, string anecdoteTitle, string anecdote, string imagePath)
        {
            ItemId = itemId;
            RoomName = roomName;
            RoomColor = roomColor;
            Year = year;
            Title = title;
            Authors = authors;
            Summary = summary;
            AnecdoteTitle = anecdoteTitle;
            Anecdote = anecdote;
            ImagePath = imagePath;
        }

        public static SheetModel From(Item item, Room room)
        {
            if (!ColorUtility.TryParseHtmlString(room.Color, out var color)) color = new Color(0.17f, 0.16f, 0.14f);
            return new SheetModel(item.Id, room.Name, color, item.Year.ToString(), item.Title, item.Authors,
                                  item.Summary, AnecdoteHeading, item.Anecdote, Coordinates.PictureResource(item));
        }
    }
}
