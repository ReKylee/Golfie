using System.IO;
using Newtonsoft.Json;
using NUnit.Framework;
using UnityEditor.Purchasing.Editor.Authoring.Core.Model;

namespace Golfie.Economy.Tests
{
    public partial class UnityIapCatalogTests
    {
        private static CatalogItem ReadListing(string path)
        {
            // Unity's imported asset is internal; its public authoring model owns the file contract.
            var listing = JsonConvert.DeserializeObject<CatalogItem>(File.ReadAllText(path));
            Assert.That(listing, Is.Not.Null, path);
            listing.CatalogListingId = "catalog/" + Path.GetFileNameWithoutExtension(path);
            return listing;
        }
    }
}
