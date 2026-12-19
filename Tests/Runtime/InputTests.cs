using System;
using System.Collections.Generic;
using NUnit.Framework;
using Tritone.Input;
using Tritone.Kernel;
using Tritone.Unity.Input;

namespace Tritone.Tests
{
    /// <summary>
    /// Verifies changed input dispatch and automatic module cleanup.
    /// </summary>
    public sealed class InputTests
    {
        [Test]
        public void InputBindings_DispatchAndReleaseWithModule()
        {
            TestInputSource source = new();
            InputConsumer consumer = new();
            var application = new GameApplicationBuilder()
                .UseInput(source)
                .AddModule(consumer)
                .Build();
            application.Start();
            source.Button = true;
            source.Axis   = 0.5f;
            FrameTime time = new(0.016, 0.016, 0.016, 0);
            application.Update(in time);
            application.Update(in time);

            Assert.AreEqual(1, consumer.ButtonCount);
            Assert.AreEqual(0.5f, consumer.Axis);
            application.Stop();
        }

        [Test]
        public void InputBindings_DisposeAndAddDuringDispatchWithoutSkippingOtherScopes()
        {
            TestInputSource source = new() { Button = true, Axis = 1f };
            using var app = new GameApplicationBuilder().UseInput(source).Build();
            app.Start();
            var input = app.Services.GetRequired<IInputService>();
            using var first = input.CreateScope();
            using var second = input.CreateScope();
            List<string> calls = new();
            first.BindButton("Jump", () =>
            {
                first.Dispose();
                second.BindAxis("Move", _ => calls.Add("new"));
            });
            first.BindButton("Jump", () => Assert.Fail("A removed button was invoked."));
            first.BindAxis("Move", _ => Assert.Fail("A removed axis was invoked."));
            second.BindAxis("Move", _ => calls.Add("existing"));

            app.Update(default);
            CollectionAssert.AreEqual(new[] { "existing" }, calls);
            app.Update(default);
            CollectionAssert.AreEqual(new[] { "existing", "new" }, calls);

            app.Stop();
            Assert.Throws<ObjectDisposedException>(() => second.BindButton("Jump", () => { }));
        }

        [Test]
        public void BindAxis_RejectsNaNAndDispatchesOnlyChangesAtZeroDeadZone()
        {
            TestInputSource source = new();
            using var app = new GameApplicationBuilder().UseInput(source).Build();
            app.Start();
            using var scope = app.Services.GetRequired<IInputService>().CreateScope();
            List<float> values = new();
            Assert.Throws<ArgumentOutOfRangeException>(() => scope.BindAxis("Move", values.Add, float.NaN));
            scope.BindAxis("Move", values.Add, 0);
            app.Update(default);
            source.Axis = 0.5f;
            app.Update(default);
            app.Update(default);
            source.Axis = 0;
            app.Update(default);
            CollectionAssert.AreEqual(new[] { 0.5f, 0f }, values);
        }

        private sealed class InputConsumer : ModuleBase
        {
            internal int ButtonCount;
            internal float Axis;

            protected override void OnStart()
            {
                BindInput("Jump", OnJump);
                Context.Input.BindAxis("Move", OnMove, 0.001f);
            }

            private void OnJump()
            {
                ButtonCount++;
            }

            private void OnMove(float value)
            {
                Axis = value;
            }
        }

        private sealed class TestInputSource : IInputSource
        {
            internal bool Button;
            internal float Axis;

            public bool GetButtonDown(string action)
            {
                var value = Button;
                Button = false;
                return value;
            }

            public float GetAxis(string action)
            {
                return Axis;
            }
        }
    }
}
