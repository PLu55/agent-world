# Simulating emotions using neural networks

Emotions can be simulated using neural networks at several different levels, ranging from superficial emotional behaviour to artificial systems in which emotions emerge as a consequence of internal regulation, learning, memory and interaction with the environment.

An important distinction is between three objectives:

| Objective             | Description                                                                               |
| --------------------- | ----------------------------------------------------------------------------------------- |
| Emotional recognition | Recognising emotions in humans through speech, language, facial expressions or behaviour. |
| Emotional expression  | Generating behaviour that appears emotional to an external observer.                      |
| Emotional mechanisms  | Implementing internal processes that serve functions analogous to biological emotions.    |

The third objective is particularly interesting from the perspective of neuroscience, artificial intelligence and consciousness.

## 1. What functions do emotions serve?

Rather than viewing emotions simply as subjective feelings, we can consider them as regulatory mechanisms that influence the behaviour of an intelligent system.

Emotions can contribute to:

- Decision-making and prioritisation.
- Evaluation of threats and opportunities.
- Allocation of attention and computational resources.
- Learning and memory formation.
- Regulation of internal physiological states.
- Motivation and goal selection.
- Social interaction.
- Prediction of future outcomes.

From this perspective, emotions are not necessarily something that should be added to an intelligent system after it has been developed. They could be an integral part of its cognitive architecture.

## 2. Different computational models of emotions

### A. Emotions as a continuous state space

Instead of representing emotions as discrete categories — happiness, fear, anger, sadness — they can be represented as positions in a multidimensional space.

A classical example is James A. Russell's *Circumplex Model of Affect* (1980), which uses two dimensions: valence and arousal. [pdodds.w3.uvm.edu](https://pdodds.w3.uvm.edu/research/papers/others/1980/russell1980a.pdf?utm_source=chatgpt.com#page=1)

- **Valence:** negative to positive.
- **Arousal:** low to high activation.

```plaintext
                      High arousal
                           │
            Fear           │          Excitement
            Anger          │          Joy
                           │
 Negative ─────────────────┼───────────────── Positive
 valence                   │                  valence
                           │
            Sadness        │          Contentment
            Boredom        │          Relaxation
                           │
                      Low arousal
```

This can be extended with additional dimensions:

- Perceived control.
- Motivation.
- Confidence.
- Security.
- Curiosity.
- Social attachment.

The emotional state becomes a continuous vector:

\\[ \mathbf{e}(t)\in\mathbb{R}^{n} \\]

This representation naturally supports mixed emotions, gradual transitions and different intensities.

### B. Appraisal theory

In appraisal theory, emotions arise from an evaluation of the relationship between an individual and its environment.

The system evaluates questions such as:

- Is this event beneficial or harmful?
- Was it expected?
- Does it interfere with my goals?
- Can I control the situation?
- Who or what caused it?

A neural network could learn to perform these evaluations.

| Appraisal pattern                        | Resulting emotional analogue |
| ---------------------------------------- | ---------------------------- |
| Threat + low perceived control           | Fear                         |
| Obstructed goal + perceived control      | Anger                        |
| Irreversible loss                        | Sadness                      |
| Unexpected positive outcome              | Joy                          |
| Uncertainty + potential information gain | Curiosity                    |
| Anticipated positive outcome             | Hope                         |
| Disappearance of a threat                | Relief                       |

The EMA (*Emotion and Adaptation*) computational model developed by Stacy Marsella and Jonathan Gratch is an example of this approach. [MarGra5.doc](https://people.ict.usc.edu/~gratch/N_Emcsr_Marsella.pdf?utm_source=chatgpt.com#page=1)

### C. Homeostatic models

A more biologically motivated approach is to let emotions originate from the regulation of internal states.

An artificial organism could have a simulated body with variables such as:

- Energy.
- Physical integrity.
- Temperature.
- Fatigue.
- Safety.
- Social needs.

Let the internal state be:

\\[ \mathbf{b}(t)=(b_1(t),b_2(t),\ldots,b_n(t)) \\]

And let \\(\mathbf{b}^{\*}\\) represent the desired internal state.

We can define a measure of homeostatic imbalance:

\\[ D(t)=\sum\_{i=1}^{n}w_i(b_i(t)-b_i^{\*})^2 \\]

A simple internal reward signal could then be:

\\[ r_t=D(t)-D(t+1) \\]

This means:

- An improvement in internal conditions generates positive reward.
- A deterioration generates negative reward.
- Anticipated deterioration can motivate preventive behaviour.

This is related to **homeostatic reinforcement learning**, developed by Mehdi Keramati and Boris Gutkin, in which rewards are derived from the regulatory needs of an organism. [pmc.ncbi.nlm.nih.gov](https://pmc.ncbi.nlm.nih.gov/articles/PMC4270100/?utm_source=chatgpt.com)

The important difference from conventional reinforcement learning is that rewards originate from the agent's own internal state rather than solely from an external reward function.

## 3. A possible neural network architecture

I would approach the simulation of emotions using several interacting neural networks rather than a single network trained to classify emotional states.

```plaintext
                    ENVIRONMENT
                     ▲       │
                     │       ▼
                  Actions   Sensory input
                     │       │
                     │       ▼
                     │   Perception network
                     │       │
                     │       ▼
                     │   Predictive world model ◄── Memory
                     │       │
                     │       ▼
                     │   Appraisal network
                     │       ▲
                     │       │
                     │   Internal body state
                     │       │
                     │       ▼
                     │   Homeostatic system
                     │       │
                     │       ▼
                     │   Emotional state
                     │       │
                     │       ▼
                 Decision and action network
```

| Subsystem              | Possible implementation                   |
| ---------------------- | ----------------------------------------- |
| Perception             | CNN, Transformer or sensory encoder       |
| World model            | Recurrent or generative neural network    |
| Memory                 | LSTM, Transformer or associative memory   |
| Homeostatic regulation | Dynamical system                          |
| Emotional dynamics     | Recurrent neural network                  |
| Decision-making        | Deep reinforcement learning               |
| Neuromodulation        | Networks controlling gains and plasticity |

It is essential that the architecture contains feedback loops. Emotions affect actions, actions change the environment, and those changes subsequently affect emotions.

## 4. Emotions as dynamical systems

Emotions have temporal properties. They emerge, persist, interact and decay. The same external stimulus may produce different reactions depending on the previous emotional state.

A continuous-time recurrent neural network (CTRNN) would therefore be a particularly interesting choice:

\\[ \boldsymbol{\tau}\odot\frac{d\mathbf{e}}{dt} = -\mathbf{e} + \tanh( W_e\mathbf{e} + W_s\mathbf{s} + W_b\mathbf{b} + W_m\mathbf{m} + \mathbf{c} ) \\]

Where:

| Variable                | Meaning                          |
| ----------------------- | -------------------------------- |
| \\(\mathbf{e}\\)        | Emotional state                  |
| \\(\mathbf{s}\\)        | Sensory input                    |
| \\(\mathbf{b}\\)        | Internal body state              |
| \\(\mathbf{m}\\)        | Memory and cognitive context     |
| \\(W_e\\)               | Recurrent emotional interactions |
| \\(\boldsymbol{\tau}\\) | Individual time constants        |
| \\(\mathbf{c}\\)        | Bias vector                      |

Such a network could exhibit:

- Rapid emotional reactions.
- Slowly changing moods.
- Emotional inertia.
- Feedback and amplification.
- Competition between emotional states.
- Emotional oscillations.
- Stable attractor states.
- Context-dependent responses.

Different time scales could be used to distinguish immediate emotional reactions, persistent moods and long-term personality traits.

Attractor dynamics might also provide computational analogues of rumination or persistent anxiety, although such analogues should not be confused with validated clinical models.

## 5. Emotions as neuromodulation

One particularly interesting possibility is that emotions are not primarily information represented by neural activity, but mechanisms that **modify how other neural networks operate**.

An emotional network could dynamically regulate:

- Neural activation thresholds.
- Learning rates.
- Synaptic plasticity.
- Attention.
- Memory consolidation.
- Exploration versus exploitation.
- Risk tolerance.
- Planning horizons.

For example, consider the learning rule:

\\[ \Delta W=-\eta(\mathbf{e}\_t)\nabla_W L \\]

Here the learning rate \\(\eta\\) is a function of the emotional state.

Similarly, the activation of a neural layer could be modulated:

\\[ \mathbf{h}= \sigma\left( \mathbf{g}(\mathbf{e})\odot(W\mathbf{x}+\mathbf{b}) \right) \\]

The emotional state controls the gain of different parts of the network.

| Emotional analogue | Possible computational effect                          |
| ------------------ | ------------------------------------------------------ |
| Fear               | Increased attention to threats and reduced risk-taking |
| Curiosity          | Increased exploratory behaviour                        |
| Confidence         | Increased exploitation of learned strategies           |
| Stress             | Greater priority for immediate outcomes                |
| Satisfaction       | Reduced urgency of goal-directed behaviour             |
| Surprise           | Increased updating of the predictive model             |

These are possible engineering choices, not direct one-to-one mappings to biological mechanisms.

There is already research into artificial neural networks with learned neuromodulation and synaptic plasticity. Thomas Miconi's work demonstrates how such networks can acquire new behavioural strategies through multiple interacting learning processes. [proceedings.mlr.press](https://proceedings.mlr.press/v202/miconi23a.html?utm_source=chatgpt.com)

## 6. Bayesian inference and emotions

This also connects to Bayesian inference and the theory of the brain as a predictive system.

In Anil Seth and Karl Friston's theory of **active interoceptive inference**, emotions are closely related to predictions and interpretations of the body's internal states. [pmc.ncbi.nlm.nih.gov](https://pmc.ncbi.nlm.nih.gov/articles/PMC5062097/?utm_source=chatgpt.com)

An artificial agent could maintain a probabilistic model of both its environment and its own internal condition:

\\[ P(\mathbf{x}\_t,\mathbf{b}\_t\mid\mathbf{o}\_{1:t}) \\]

Where:

- \\(\mathbf{x}\_t\\) is the external world state.
- \\(\mathbf{b}\_t\\) is the internal body state.
- \\(\mathbf{o}\_{1:t}\\) represents accumulated observations.

The agent continually predicts the consequences of potential actions for both states.

Emotional analogues could arise from different forms of prediction and evaluation:

| Emotional analogue | Predictive interpretation                    |
| ------------------ | -------------------------------------------- |
| Fear               | Prediction of future harm                    |
| Anxiety            | Uncertainty concerning possible harm         |
| Hope               | Prediction of a possible improvement         |
| Surprise           | An unexpected observation                    |
| Relief             | Reduction in predicted danger                |
| Curiosity          | Opportunity to reduce uncertainty            |
| Frustration        | Repeated failure to achieve a predicted goal |

An important property of this approach is that emotions need not react only to the present. They can originate from imagined future situations.

## 7. Can emotions emerge without being explicitly programmed?

This is perhaps the most interesting research question.

Imagine constructing an artificial organism with:

1. A simulated body with regulatory needs.
2. An environment containing resources and dangers.
3. A neural network that learns to predict its environment.
4. A memory system.
5. Reinforcement learning driven by internal needs.
6. Recurrent neuromodulatory networks.
7. No predefined emotional categories.

During training, the system might develop internal regulatory states that functionally resemble emotions:

- Anticipatory avoidance resembling fear.
- Exploratory motivation resembling curiosity.
- Behavioural disengagement resembling disappointment.
- Resource acquisition motivation resembling desire.
- Protective behaviour resembling attachment, in a social environment.

The experiment would then be to investigate whether these states emerge spontaneously.

One could use PCA, clustering, dimensionality reduction and causal interventions in the neural networks to investigate the structure and function of the emerging emotional states.

The crucial test would be whether manipulating an internal state systematically changes behaviour, learning, attention and decision-making.

## 8. The relationship to consciousness

There remains a fundamental distinction between:

- **Simulating emotional expression.**
- **Implementing the functional mechanisms of emotions.**
- **Subjectively experiencing emotions.**

An artificial system could potentially achieve the first two without achieving the third.

On the other hand, if emotions in biological organisms arise from information processing, recurrent interactions, self-regulation and predictive modelling, it is reasonable to investigate whether similar mechanisms in artificial systems could provide some of the prerequisites for subjective experience.

This remains an open scientific and philosophical question.

## 9. Relevant research and literature

| Researcher                       | Publication or theory                                                                                                                                                          |
| -------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| James A. Russell                 | *A Circumplex Model of Affect* (1980)                                                                                                                                          |
| Antonio Damasio                  | *Descartes' Error* (1994), somatic marker hypothesis                                                                                                                           |
| Rosalind Picard                  | *Affective Computing* (1997)                                                                                                                                                   |
| Stacy Marsella & Jonathan Gratch | EMA computational model of emotion                                                                                                                                             |
| Mehdi Keramati & Boris Gutkin    | [Homeostatic Reinforcement Learning](https://doi.org/10.7554/eLife.04811) (2014)                                                                                               |
| Anil Seth & Karl Friston         | [Active Interoceptive Inference and the Emotional Brain](https://doi.org/10.1098/rstb.2016.0007) (2016)                                                                        |
| Moerland, Broekens & Jonker      | [Emotion in Reinforcement Learning Agents and Robots: A Survey](https://doi.org/10.1007/s10994-017-5666-0) (2018)                                                              |
| Thomas Miconi                    | [Learning to Acquire Novel Cognitive Tasks with Evolution, Plasticity and Meta-meta-learning](https://proceedings.mlr.press/v202/miconi23a.html?utm_source=chatgpt.com) (2023) |

## 10. Recommended experimental approach

If I were implementing such a system from scratch, I would begin with:

- A simple two-dimensional simulated environment.
- Artificial organisms with internal homeostatic needs.
- Continuous-time recurrent neural networks.
- Predictive world models.
- Homeostatic reinforcement learning.
- Trainable neuromodulation.
- Multiple interacting time scales.

I would deliberately avoid training the system on human-labelled emotions.

The proposed architecture is an experimental design rather than an established, biologically validated model. Its purpose would be to investigate a particular hypothesis:

**Emotions are not explicitly programmed states of an intelligent system, but emergent regulatory processes arising from the interaction between internal needs, memory, prediction, learning and the environment.**