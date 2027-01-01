using Unity.Collections;
using Unity.Mathematics;

namespace AgentWorld
{
    // A neural network with one hidden layer (tanh) and up to four linear
    // outputs. Its weights are a part of a larger array. Allocates nothing.
    public readonly struct TinyNetwork
    {
        public readonly int First, Inputs, Hidden, Outputs; // First: index of its first weight

        public TinyNetwork(int first, int inputs, int hidden, int outputs)
        {
            First = first;
            Inputs = inputs;
            Hidden = hidden;
            Outputs = outputs;
        }

        // Each unit has a weight per input and a bias after them.
        public int End => OutputWeights + Outputs * (Hidden + 1);
        int OutputWeights => First + Hidden * (Inputs + 1);

        // Random hidden units and silent outputs: the network starts by giving its biases.
        public void Initialize(NativeArray<float> weights, ref Random rng, float outputBias)
        {
            for (int i = First; i < OutputWeights; i++)
                weights[i] = rng.NextFloat(-1f, 1f);
            for (int i = OutputWeights; i < End; i++)
                weights[i] = (i - OutputWeights) % (Hidden + 1) == Hidden ? outputBias : 0f;
        }

        public float4 Predict(in NativeArray<float> weights, in FixedList64Bytes<float> input)
        {
            return Predict(weights, input, out _);
        }

        float4 Predict(in NativeArray<float> weights, in FixedList64Bytes<float> input, out FixedList64Bytes<float> hidden)
        {
            hidden = default;
            int w = First;
            for (int h = 0; h < Hidden; h++)
            {
                float sum = 0f;
                for (int i = 0; i < Inputs; i++)
                    sum += weights[w++] * input[i];
                hidden.Add(math.tanh(sum + weights[w++]));
            }
            float4 output = 0f;
            for (int o = 0; o < Outputs; o++)
            {
                for (int h = 0; h < Hidden; h++)
                    output[o] += weights[w++] * hidden[h];
                output[o] += weights[w++];
            }
            return output;
        }

        // One step of gradient descent on the squared error. error is the wanted
        // output minus the predicted one.
        public void Learn(NativeArray<float> weights, in FixedList64Bytes<float> input, float4 error, float rate)
        {
            Predict(weights, input, out var hidden);
            for (int h = 0; h < Hidden; h++)
            {
                float back = 0f;
                for (int o = 0; o < Outputs; o++)
                    back += error[o] * weights[OutputWeights + o * (Hidden + 1) + h];
                back *= rate * (1f - hidden[h] * hidden[h]);
                int w = First + h * (Inputs + 1);
                for (int i = 0; i < Inputs; i++)
                    weights[w + i] += back * input[i];
                weights[w + Inputs] += back;
            }
            for (int o = 0; o < Outputs; o++)
            {
                int w = OutputWeights + o * (Hidden + 1);
                for (int h = 0; h < Hidden; h++)
                    weights[w + h] += rate * error[o] * hidden[h];
                weights[w + Hidden] += rate * error[o];
            }
        }
    }
}
