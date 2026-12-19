using System.IO;
using System.Threading;
using NUnit.Framework;
using Tritone.Unity.ContentUpdates;

namespace Tritone.Tests
{
    public sealed class HttpContentUpdateSourceTests
    {
        [Test]
        public void GetManifestAsync_LargestRetryCountStillChecksCancellation()
        {
            var options = new ContentUpdateOptions("https://example.org/manifest",
                                                    "https://example.org/data", Path.GetTempPath(),
                                                    retryCount: int.MaxValue);
            var source = new HttpContentUpdateSource(options);
            Assert.IsTrue(source.GetManifestAsync(new CancellationToken(true)).IsCanceled);
        }

        [TestCase("https://example.org/data?version=2#release")]
        [TestCase("https://example.org/data/?version=2")]
        public void CreateBundleUri_AppendsEscapedSegmentsBeforeTheQuery(string root)
        {
            var options = new ContentUpdateOptions("https://example.org/manifest", root, Path.GetTempPath());
            var source = new HttpContentUpdateSource(options);
            var bundle = source.CreateBundleUri("nested/asset #1.bundle");
            Assert.AreEqual("https://example.org/data/nested/asset%20%231.bundle?version=2", bundle.AbsoluteUri);
        }
    }
}
