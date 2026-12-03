using UnityEngine;
using UnityEngine.Rendering;

namespace PillarsAbove
{
    internal sealed class MushroomBlockEffects : MonoBehaviour
    {
        internal enum Change { Placed, Removed, Grew, Broke }
        private ParticleSystem spores;
        private Material material;
        private readonly System.Random random = new System.Random(6287);

        private void Awake()
        {
            var shader = Shader.Find("PillarsAbove/SporeParticles");
            if (shader == null) return;
            material = new Material(shader) { name = "Mushroom block particles" };
            spores = gameObject.AddComponent<ParticleSystem>();
            var main = spores.main;
            main.loop = false;
            main.playOnAwake = false;
            main.maxParticles = 1400;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 0.28f;
            var emission = spores.emission;
            emission.enabled = false;
            var renderer = GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            spores.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        internal void Burst(Vector3 center, Color color, Change change)
        {
            if (spores == null) return;
            var growing = change == Change.Grew || change == Change.Placed;
            var count = change == Change.Broke ? 24 : change == Change.Grew ? 20 : 14;
            var speed = change == Change.Broke ? 2.6f : growing ? 1.6f : 2.1f;
            for (var index = 0; index < count; index++)
            {
                var direction = new Vector3(Range(-1f, 1f), Range(growing ? 0.35f : -0.1f, 1f), Range(-1f, 1f)).normalized;
                var particle = new ParticleSystem.EmitParams
                {
                    position = center + direction * Range(0.06f, 0.32f),
                    velocity = direction * Range(speed * 0.56f, speed),
                    startColor = Color.Lerp(color, Color.white, Range(0f, 0.32f)),
                    startSize = Range(0.08f, change == Change.Broke ? 0.19f : 0.14f),
                    startLifetime = Range(0.38f, growing ? 0.83f : 0.63f),
                    applyShapeToPosition = false
                };
                spores.Emit(particle, 1);
            }
        }

        internal void Clear()
        {
            if (spores != null) spores.Clear();
        }

        private float Range(float low, float high) => Mathf.Lerp(low, high, (float)random.NextDouble());

        private void OnDestroy()
        {
            if (material != null) PillarGridGenerator.DestroyRuntimeObject(material);
        }
    }
}
