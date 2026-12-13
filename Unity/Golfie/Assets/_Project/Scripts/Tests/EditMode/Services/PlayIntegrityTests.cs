using System;
using NUnit.Framework;

namespace Golfie.Services.Tests
{
    [Category("Unit")]
    public sealed class PlayIntegrityTests
    {
        [Test]
        public void EditorCannotSubstituteAnIntegrityProof()
        {
            var integrity = new PlayIntegrity(1234);
            Assert.Throws<PlatformNotSupportedException>(() => integrity.RequestAsync(new string('a', 43)));
        }

        [Test]
        public void IntegrityRequiresAConfiguredProjectNumber()
        {
            Assert.Throws<InvalidOperationException>(() => new PlayIntegrity(0).RequestAsync(new string('a', 43)));
        }
    }
}
