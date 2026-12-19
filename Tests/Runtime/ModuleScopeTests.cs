using System;
using System.Collections.Generic;
using NUnit.Framework;
using Tritone.Kernel;

namespace Tritone.Tests
{
    /// <summary>
    /// Verifies generic module ownership and complete reverse-order cleanup.
    /// </summary>
    public sealed class ModuleScopeTests
    {
        [Test]
        public void Stop_ReportsBothModuleAndOwnedResourceFailures()
        {
            using var application = new GameApplicationBuilder().AddModule(new FailingStopModule()).Build();
            application.Start();

            var failures = Assert.Throws<AggregateException>(application.Stop).Flatten();
            Assert.AreEqual(2, failures.InnerExceptions.Count);
            Assert.IsInstanceOf<ArgumentException>(failures.InnerExceptions[0]);
            Assert.IsInstanceOf<InvalidOperationException>(failures.InnerExceptions[1]);
        }

        private sealed class FailingStopModule : ModuleBase
        {
            protected override void OnConfigure(IServiceRegistry services)
            {
                Context.Scope.Own(new TestResource(1, new List<int>(), true));
            }

            protected override void OnStop() => throw new ArgumentException("Expected module failure.");
        }

        [Test]
        public void Dispose_ReleasesAllResourcesInReverseOrder()
        {
            List<int> order = new();
            ModuleScope scope = new();
            scope.Own(new TestResource(1, order));
            scope.Own(new TestResource(2, order, true));
            scope.Own(new TestResource(3, order));

            Assert.Throws<AggregateException>(scope.Dispose);
            CollectionAssert.AreEqual(new[] { 3, 2, 1 }, order);
            Assert.DoesNotThrow(scope.Dispose);
        }

        private sealed class TestResource : IDisposable
        {
            // Stores the identifier appended during disposal.
            private readonly int mId;

            // Stores shared disposal order.
            private readonly List<int> mOrder;

            // Indicates whether disposal should fail after recording.
            private readonly bool mThrow;

            internal TestResource(int id, List<int> order, bool shouldThrow = false)
            {
                mId    = id;
                mOrder = order;
                mThrow = shouldThrow;
            }

            public void Dispose()
            {
                mOrder.Add(mId);
                if (mThrow)
                    throw new InvalidOperationException("Expected test failure.");
            }
        }
    }
}
