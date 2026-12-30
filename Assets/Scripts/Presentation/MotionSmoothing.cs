using Unity.Mathematics;
using Unity.Transforms;

namespace AgentWorld
{
    public static class MotionSmoothing
    {
        // How far display time has moved from the latest fixed step towards
        // the next one: 0 draws the previous state, 1 the latest.
        public static float BlendFactor(double displayTime, in LastFixedStep step)
        {
            if (step.DeltaTime <= 0f)
                return 1f;
            return (float)math.saturate((displayTime - step.ElapsedTime) / step.DeltaTime);
        }

        public static LocalTransform Blend(in LocalTransform previous, in LocalTransform latest, float t)
        {
            return LocalTransform.FromPositionRotationScale(
                math.lerp(previous.Position, latest.Position, t),
                math.slerp(previous.Rotation, latest.Rotation, t),
                math.lerp(previous.Scale, latest.Scale, t));
        }
    }
}
