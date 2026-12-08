using System.Linq;
using Museum.Data;
using Museum.Sheets;
using NUnit.Framework;
using UnityEngine;

namespace Museum.Tests
{
    public class SheetModelTests
    {
        static MuseumContent Content() => MuseumLoader.LoadFromResources();

        [Test]
        public void CopiesTheFieldsOfARealItem()
        {
            var content = Content();
            var item = content.GetItem("essor-photovoltaique");
            var model = SheetModel.From(item, content.GetRoom(item.RoomId));
            Assert.AreEqual("essor-photovoltaique", model.ItemId);
            Assert.AreEqual(content.GetRoom("energie").Name, model.RoomName);
            Assert.AreEqual("2008", model.Year);
            Assert.AreEqual(item.Title, model.Title);
            Assert.AreEqual(item.Authors, model.Authors);
            Assert.AreEqual(item.Summary, model.Summary);
            Assert.AreEqual(item.Anecdote, model.Anecdote);
            Assert.AreEqual("Images/energie/essor-photovoltaique", model.ImagePath);
            Assert.IsTrue(ColorUtility.TryParseHtmlString(content.GetRoom("energie").Color, out var color));
            Assert.AreEqual(color, model.RoomColor);
        }

        [Test]
        public void AnecdoteHasTheSiteTitle()
        {
            var content = Content();
            var item = content.Rooms.SelectMany(r => r.Items).First();
            Assert.AreEqual("Le saviez-vous ?", SheetModel.From(item, content.GetRoom(item.RoomId)).AnecdoteTitle);
        }

        [Test]
        public void NoImageGivesANullPath()
        {
            var item = new Item { Id = "x", Title = "T", Year = 2040, Authors = "A", Summary = "S", Anecdote = "N", Image = null, RoomId = "r" };
            var room = new Room { Id = "r", Name = "Salle", Color = "#112233" };
            Assert.IsNull(SheetModel.From(item, room).ImagePath);
        }

        [Test]
        public void NeverCarriesTheSource()
        {
            var content = Content();
            var fields = typeof(SheetModel).GetProperties();
            Assert.IsFalse(fields.Any(f => f.Name.Contains("Source")));
            foreach (var item in content.Rooms.SelectMany(r => r.Items))
            {
                var m = SheetModel.From(item, content.GetRoom(item.RoomId));
                foreach (var f in fields.Where(f => f.PropertyType == typeof(string)))
                    Assert.AreNotEqual(item.Source, f.GetValue(m), $"{item.Id}.{f.Name}");
            }
        }
    }
}
