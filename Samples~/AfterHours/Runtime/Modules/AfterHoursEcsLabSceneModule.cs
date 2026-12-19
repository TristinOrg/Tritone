using AfterHours.Entities;
using Tritone.Entities;
using Tritone.Kernel;

namespace AfterHours.Modules
{
    /// <summary>Seeds and owns the ECS lab's scene world for the duration of the lab.</summary>
    public sealed class AfterHoursEcsLabSceneModule : ModuleBase
    {
        protected override void OnStart()
        {
            AfterHoursEcsLabWorld.Bind(Context.Entities.Scene);
            AfterHoursEcsLabWorld.Spawn();
            AfterHoursEcsLabWorld.Spawn();
        }

        protected override void OnStop() => AfterHoursEcsLabWorld.Unbind();
    }

    /// <summary>Small interactive bridge used by the ECS lab's UI.</summary>
    public static class AfterHoursEcsLabWorld
    {
        private static EntityWorld sWorld;
        public static bool IsReady => sWorld != null;

        internal static void Bind(EntityWorld world) => sWorld = world;
        internal static void Unbind() => sWorld = null;

        public static int Count => sWorld?.Query<EvidenceMarkerComponent>().Count ?? 0;

        public static float FirstPulse
        {
            get
            {
                Read(out _, out var pulse);
                return pulse;
            }
        }

        internal static void Read(out int count, out float pulse)
        {
            count = 0;
            pulse = 0f;
            if (sWorld == null)
                return;

            var query = sWorld.Query<EvidenceMarkerComponent>();
            count = query.Count;
            if (count != 0)
                pulse = query.GetComponent(0).Pulse;
        }

        public static void Spawn()
        {
            if (sWorld == null) return;
            var index = Count;
            var entity = sWorld.Create();
            sWorld.Add(entity, new EvidenceMarkerComponent
            {
                LocationIndex = index,
                HasEvidence = index % 2 == 0,
                Pulse = 0f
            });
        }

        public static void Reset()
        {
            if (sWorld == null) return;
            var query = sWorld.Query<EvidenceMarkerComponent>();
            for (int i = query.Count - 1; i >= 0; i--)
                sWorld.Destroy(query.GetEntity(i));
        }
    }
}
