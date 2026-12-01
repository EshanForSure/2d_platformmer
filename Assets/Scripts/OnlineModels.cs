using System;
using System.Collections.Generic;
using UnityEngine;

// Small online-learning models used by RadamesBrain. No external ML package: plain C#, trained one sample at a time.

/// <summary>One hidden layer (tanh) + softmax, trained with Adam. Predicts a probability for each of nOut classes.</summary>
[Serializable]
public class OnlineMLP
{
    public int nIn, nHid, nOut;
    public float[] w1, b1, w2, b2;

    [NonSerialized] private float[] mw1, vw1, mb1, vb1, mw2, vw2, mb2, vb2;
    [NonSerialized] private float[] h, p, dz, dl;
    [NonSerialized] private int step;

    public OnlineMLP() { }

    public OnlineMLP(int nIn, int nHid, int nOut, int seed)
    {
        this.nIn = nIn; this.nHid = nHid; this.nOut = nOut;
        var r = new System.Random(seed);
        w1 = new float[nHid * nIn]; b1 = new float[nHid];
        w2 = new float[nOut * nHid]; b2 = new float[nOut];
        float s1 = Mathf.Sqrt(2f / (nIn + nHid)), s2 = Mathf.Sqrt(2f / (nHid + nOut));
        for (int i = 0; i < w1.Length; i++) w1[i] = Gauss(r) * s1;
        for (int i = 0; i < w2.Length; i++) w2[i] = Gauss(r) * s2;
    }

    private static float Gauss(System.Random r)
    {
        double u1 = 1.0 - r.NextDouble(), u2 = r.NextDouble();
        return (float)(Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2));
    }

    private void Ensure()
    {
        if (h != null) return;
        mw1 = new float[w1.Length]; vw1 = new float[w1.Length]; mb1 = new float[b1.Length]; vb1 = new float[b1.Length];
        mw2 = new float[w2.Length]; vw2 = new float[w2.Length]; mb2 = new float[b2.Length]; vb2 = new float[b2.Length];
        h = new float[nHid]; p = new float[nOut]; dz = new float[nHid]; dl = new float[nOut];
    }

    private void Forward(float[] x)
    {
        for (int j = 0; j < nHid; j++)
        {
            float s = b1[j];
            int o = j * nIn;
            for (int i = 0; i < nIn; i++) s += w1[o + i] * x[i];
            h[j] = (float)Math.Tanh(s);
        }
        float max = -1e9f;
        for (int k = 0; k < nOut; k++)
        {
            float s = b2[k];
            int o = k * nHid;
            for (int j = 0; j < nHid; j++) s += w2[o + j] * h[j];
            p[k] = s;
            if (s > max) max = s;
        }
        float sum = 0f;
        for (int k = 0; k < nOut; k++) { p[k] = Mathf.Exp(p[k] - max); sum += p[k]; }
        for (int k = 0; k < nOut; k++) p[k] /= sum;
    }

    public float[] Predict(float[] x)
    {
        Ensure();
        Forward(x);
        var o = new float[nOut];
        Array.Copy(p, o, nOut);
        return o;
    }

    private static void Adam(ref float w, ref float m, ref float v, float g, float lr, float bc1, float bc2)
    {
        m = 0.9f * m + 0.1f * g;
        v = 0.999f * v + 0.001f * g * g;
        w -= lr * (m / bc1) / (Mathf.Sqrt(v / bc2) + 1e-8f);
    }

    /// <summary>One gradient step on a labelled sample. Returns the cross-entropy loss before the step.</summary>
    public float Train(float[] x, int y, float weight, float lr)
    {
        Ensure();
        Forward(x);
        float loss = -Mathf.Log(Mathf.Max(p[y], 1e-4f));
        step++;
        float bc1 = 1f - Mathf.Pow(0.9f, step), bc2 = 1f - Mathf.Pow(0.999f, step);
        const float decay = 1e-4f;

        for (int k = 0; k < nOut; k++) dl[k] = (p[k] - (k == y ? 1f : 0f)) * weight;
        for (int j = 0; j < nHid; j++)
        {
            float s = 0f;
            for (int k = 0; k < nOut; k++) s += w2[k * nHid + j] * dl[k];
            dz[j] = s * (1f - h[j] * h[j]);
        }

        for (int k = 0; k < nOut; k++)
        {
            int o = k * nHid;
            for (int j = 0; j < nHid; j++)
                Adam(ref w2[o + j], ref mw2[o + j], ref vw2[o + j], dl[k] * h[j] + decay * w2[o + j], lr, bc1, bc2);
            Adam(ref b2[k], ref mb2[k], ref vb2[k], dl[k], lr, bc1, bc2);
        }
        for (int j = 0; j < nHid; j++)
        {
            int o = j * nIn;
            for (int i = 0; i < nIn; i++)
                Adam(ref w1[o + i], ref mw1[o + i], ref vw1[o + i], dz[j] * x[i] + decay * w1[o + i], lr, bc1, bc2);
            Adam(ref b1[j], ref mb1[j], ref vb1[j], dz[j], lr, bc1, bc2);
        }
        return loss;
    }
}

/// <summary>
/// Habit model: counts what the player did in a context (boss attack, last action, the one before), with older counts fading.
/// Predictions blend orders 0, 1 and 2 (back-off), trusting a longer context only as much as it has been seen.
/// Learns from very few samples, which is what the neural net cannot do.
/// </summary>
[Serializable]
public class NGramPredictor
{
    public int K = 8;
    public List<string> keys = new List<string>();
    public List<float> counts = new List<float>();
    [NonSerialized] private Dictionary<string, int> index;

    private int Find(string key, bool create)
    {
        if (index == null)
        {
            index = new Dictionary<string, int>();
            for (int i = 0; i < keys.Count; i++) index[keys[i]] = i;
        }
        if (index.TryGetValue(key, out int row)) return row;
        if (!create) return -1;
        row = keys.Count;
        keys.Add(key);
        for (int k = 0; k < K; k++) counts.Add(0f);
        index[key] = row;
        return row;
    }

    public void Update(string[] ctxs, int label)
    {
        for (int c = 0; c < ctxs.Length; c++)
        {
            int row = Find(ctxs[c], true) * K;
            for (int k = 0; k < K; k++) counts[row + k] *= 0.985f;
            counts[row + label] += 1f;
        }
    }

    /// <summary>ctxs go from the shortest context to the longest.</summary>
    public float[] Predict(string[] ctxs)
    {
        var p = new float[K];
        for (int k = 0; k < K; k++) p[k] = 1f / K;
        for (int c = 0; c < ctxs.Length; c++)
        {
            int r = Find(ctxs[c], false);
            if (r < 0) continue;
            int row = r * K;
            float total = 0f;
            for (int k = 0; k < K; k++) total += counts[row + k];
            if (total < 0.01f) continue;
            float conf = total / (total + 3f);
            for (int k = 0; k < K; k++) p[k] = (1f - conf) * p[k] + conf * counts[row + k] / total;
        }
        return p;
    }
}

/// <summary>Logistic regression for "will this attack hit?". The hand-made prior is the starting point; it learns a correction.</summary>
[Serializable]
public class OnlineLogit
{
    public float[] w;
    public float b;

    public OnlineLogit() { }
    public OnlineLogit(int n) { w = new float[n]; }

    public float Predict(float[] x, float priorLogit)
    {
        float s = priorLogit + b;
        for (int i = 0; i < w.Length; i++) s += w[i] * x[i];
        return 1f / (1f + Mathf.Exp(-s));
    }

    public void Train(float[] x, float y, float priorLogit, float lr)
    {
        float g = Predict(x, priorLogit) - y;
        for (int i = 0; i < w.Length; i++) w[i] -= lr * (g * x[i] + 0.002f * w[i]);
        b -= lr * g;
    }
}
