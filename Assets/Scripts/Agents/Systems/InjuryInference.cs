using Unity.Collections;
using Unity.Mathematics;

namespace AgentWorld
{
    // Infers what causes the integrity signal. The agent holds two explanations,
    // normal healing and an ongoing injury. Each predicts the signal, and the
    // better prediction gains probability. A danger believed to be close makes
    // an injury more likely beforehand. (An interacting multiple model filter.)
    public static class InjuryInference
    {
        // The agent's own model of harm. It need not match a danger's real rate.
        public const float ExpectedHarmRate = 0.1f;

        // How often injuries start and stop, per second. Crossing a danger takes
        // a few seconds, so an injury of unknown cause is expected to last as well.
        const float StartNearDanger = 2f, StartElsewhere = 0.02f;
        const float StopNearDanger = 0.2f, StopElsewhere = 0.5f;

        // The nearest danger the agent believes it may be touching, 0 if none.
        public static uint FindDanger(NativeArray<AgentWorldBelief> beliefs, float2 position)
        {
            uint nearest = 0u;
            float nearestDistance = float.MaxValue;
            for (int i = 0; i < beliefs.Length; i++)
            {
                var belief = beliefs[i];
                if (belief.Kind != PerceptKind.Danger)
                    continue;
                float distance = math.distance(belief.Position, position);
                if (distance <= belief.Radius + math.sqrt(belief.Variance)
                    && (distance < nearestDistance || (distance == nearestDistance && belief.Id < nearest)))
                {
                    nearest = belief.Id;
                    nearestDistance = distance;
                }
            }
            return nearest;
        }

        public static AgentInjuryBelief Step(
            AgentInjuryBelief belief, float signal, float signalVariance, uint nearbyDanger, float dt)
        {
            bool near = nearbyDanger != 0u;
            float start = 1f - math.exp(-(near ? StartNearDanger : StartElsewhere) * dt);
            float stop = 1f - math.exp(-(near ? StopNearDanger : StopElsewhere) * dt);

            // Prior probability of each explanation, before the signal.
            float2 before = new float2(1f - belief.Probability, belief.Probability);
            float2 stay = before * new float2(1f - start, 1f - stop);
            float2 change = before.yx * new float2(stop, start);
            float2 prior = stay + change;

            // Each explanation starts from a blend of both, by how likely it
            // was that the agent came from the other one.
            float2 changed = change / prior;
            float2 mean = math.lerp(belief.Mean, belief.Mean.yx, changed);
            float2 variance = math.lerp(
                belief.Variance + Square(belief.Mean - mean),
                belief.Variance.yx + Square(belief.Mean.yx - mean), changed);

            // Predict.
            mean += (AgentMetabolismSystem.HealRate - new float2(0f, ExpectedHarmRate)) * dt;
            variance += AgentBodyBeliefSystem.ProcessNoise * dt;

            // Correct, and judge each explanation by its prediction error.
            float2 error = signal - mean;
            float2 expected = variance + signalVariance;
            float2 logLikelihood = -0.5f * (Square(error) / expected + math.log(expected));
            float2 gain = variance / expected;

            float2 weight = prior * math.exp(logLikelihood - math.cmax(logLikelihood));
            // Never fully certain, so that a new signal can always change its mind.
            belief.Probability = math.clamp(weight.y / math.csum(weight), 1e-6f, 1f - 1e-6f);
            belief.Mean = mean + gain * error;
            belief.Variance = variance * (1f - gain);
            belief.Source = belief.Probability > 0.5f ? nearbyDanger : 0u;
            return belief;
        }

        // Believed integrity over both explanations.
        public static void Combine(in AgentInjuryBelief belief, out float mean, out float variance)
        {
            float2 probability = new float2(1f - belief.Probability, belief.Probability);
            mean = math.dot(probability, belief.Mean);
            variance = math.dot(probability, belief.Variance + Square(belief.Mean - mean));
        }

        static float2 Square(float2 value) => value * value;
    }
}
