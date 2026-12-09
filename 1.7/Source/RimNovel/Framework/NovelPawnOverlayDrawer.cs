using UnityEngine;
using Verse;

namespace RimNovelFramework
{
    public enum NovelOverheadState { None, MainStory, CasualOrSide }

    // Renders floating status icons above pawns with pending or daily dialogues
    [StaticConstructorOnStartup]
    public static class NovelPawnOverlayDrawer
    {
        private static readonly Material QuestionMarkMat = MaterialPool.MatFrom("UI/Overlays/QuestionMark", ShaderDatabase.MetaOverlay);
        private static readonly Material ExclamationMarkMat = MaterialPool.MatFrom("UI/Overlays/QuestionMark", ShaderDatabase.MetaOverlay);

        private const float BaseAltitudeOffset = 0.05f;
        private const float HeadOverlayZOffset = 0.85f;
        private const float PulseFrequency = 4f;
        private const float BobAmplitude = 0.06f;

        public static void RenderPawnOverlay(Pawn pawn, NovelOverheadState state)
        {
            if (state == NovelOverheadState.None || pawn == null || !pawn.Spawned) return;
            if (pawn.Downed || pawn.InMentalState || pawn.Drafted) return;

            Material mat = state == NovelOverheadState.MainStory ? ExclamationMarkMat : QuestionMarkMat;
            if (mat == null) return;

            Vector3 drawPos = pawn.DrawPos;
            float bobOffset = Mathf.Sin((Time.realtimeSinceStartup + pawn.thingIDNumber * 0.37f) * PulseFrequency) * BobAmplitude;

            drawPos.z += HeadOverlayZOffset + bobOffset;
            drawPos.y = Altitudes.AltitudeFor(AltitudeLayer.MetaOverlays) + BaseAltitudeOffset;

            float alpha = 0.75f + 0.25f * Mathf.Sin(Time.realtimeSinceStartup * PulseFrequency);

            MaterialPropertyBlock propBlock = new MaterialPropertyBlock();
            Color iconColor = state == NovelOverheadState.MainStory
                ? new Color(1f, 0.82f, 0.2f, alpha)
                : new Color(0.6f, 0.9f, 1f, alpha);
            propBlock.SetColor(ShaderPropertyIDs.Color, iconColor);

            Matrix4x4 matrix = Matrix4x4.TRS(drawPos, Quaternion.identity, Vector3.one);
            Graphics.DrawMesh(MeshPool.plane08, matrix, mat, 0, null, 0, propBlock);
        }
    }
}
