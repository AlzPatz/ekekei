namespace EkEkEi.Graphics;

/// <summary>One shockwave quad vertex: world position, texcoord and intensity (the 5 floats of <c>sw_vertices</c>).</summary>
public readonly record struct ShockwaveVertex(float X, float Y, float U, float V, float Intensity);

/// <summary>
/// The CPU side of the shockwave system, ported from <c>legacy/altplayground.xyz/js/engine/e_graphics.js</c>: the 100
/// slots (:236-248), <c>resetShockWave</c> (:312-325), <c>triggerShockWave</c> (:327-354), <c>updateShockWaveSystem</c>
/// (:1171-1199) and the vertex fill of <c>updateShockWaveBuffer</c> (:1201-1272), with no GL upload (that is P8a's).
/// The <c>sw_*</c> arrays are <c>Float32Array</c>/<c>Int8Array</c> in the JS: every store is cast to float (sbyte) and
/// every read is widened to double, with the arithmetic in double as JS numbers are.
/// </summary>
public sealed class ShockwaveSystem
{
    /// <summary>e_graphics.js:236 <c>sw_max_number = 100</c>.</summary>
    public const int MaxNumber = 100;

    /// <summary>e_graphics.js:1210 <c>sw_vertexSizeInFloats</c>: x, y, u, v, intensity.</summary>
    public const int VertexSizeInFloats = 5;

    /// <summary>e_graphics.js:237 <c>sw_num_active</c>.</summary>
    public int NumActive;

    // e_graphics.js:238-248
    public readonly sbyte[] Active = new sbyte[MaxNumber];
    public readonly float[] X = new float[MaxNumber];
    public readonly float[] Y = new float[MaxNumber];
    public readonly float[] S = new float[MaxNumber];
    public readonly float[] I = new float[MaxNumber];
    public readonly float[] Count = new float[MaxNumber];
    public readonly float[] Min = new float[MaxNumber];
    public readonly float[] Max = new float[MaxNumber];
    public readonly float[] Duration = new float[MaxNumber];
    public readonly float[] Intensity = new float[MaxNumber];

    private readonly List<ShockwaveVertex> _quads = new(4 * MaxNumber);

    public ShockwaveSystem()
    {
        Reset();
    }

    /// <summary>
    /// The vertices of the last <see cref="BuildQuads"/>: 4 per live wave in slot order (v0 top-left, v1 top-right,
    /// v2 bottom-left, v3 bottom-right). Empty when no wave was live.
    /// </summary>
    public IReadOnlyList<ShockwaveVertex> Quads => _quads;

    // e_graphics.js:312-325 resetShockWave. NumActive is not touched, as in the JS (it is 0 at construction).
    public void Reset()
    {
        for (var s = 0; s < MaxNumber; s++)
        {
            Active[s] = -1;
            X[s] = 0.0f;
            Y[s] = 0.0f;
            S[s] = 0.0f;
            I[s] = 0.0f;
            Count[s] = 0.0f;
            Min[s] = 0.0f;
            Max[s] = 0.0f;
            Intensity[s] = 0.0f;
            Duration[s] = 0.0f;
        }
    }

    // e_graphics.js:327-354 triggerShockWave. S and I are not set here (the JS's TO DO at :349); the update that follows
    // in the same frame sets them.
    public void Trigger(double x, double y, double min, double max, double duration, double intensity)
    {
        if (NumActive == MaxNumber)
        {
            Console.WriteLine("Max Number of ShockWaves reached (remove this debug comment in final)");
            return;
        }

        // Find empty
        var indexToUse = -1;
        for (var s = 0; s < MaxNumber; s++)
        {
            if (Active[s] == -1)
            {
                indexToUse = s;
                break; // the JS's `s = this.sw_max_number` loop drop
            }
        }

        Active[indexToUse] = 1;
        X[indexToUse] = (float)x;
        Y[indexToUse] = (float)y;
        Min[indexToUse] = (float)min;
        Max[indexToUse] = (float)max;
        Intensity[indexToUse] = (float)intensity;
        Duration[indexToUse] = (float)duration;
        Count[indexToUse] = 0.0f;
        NumActive++;
    }

    // e_graphics.js:1171-1199 updateShockWaveSystem; dt is frameTimer.seconds.
    public void Update(double dt)
    {
        if (NumActive == 0)
        {
            return;
        }

        var wCount = 0;
        for (var s = 0; s < MaxNumber; s++)
        {
            if (Active[s] == 1)
            {
                wCount++;
                Count[s] = (float)(Count[s] + dt);

                // Strict >: a count that lands exactly on the duration is still live, at frac 1.
                if ((double)Count[s] > (double)Duration[s])
                {
                    Active[s] = -1;
                    NumActive--;
                    wCount--;
                }
                else
                {
                    var frac = Count[s] / (double)Duration[s];
                    S[s] = (float)(Min[s] + (frac * ((double)Max[s] - Min[s])));
                    frac = 1.0 - frac;
                    I[s] = (float)(frac * Intensity[s]);
                }

                if (wCount == NumActive)
                {
                    break; // Early loop drop out
                }
            }
        }
    }

    // e_graphics.js:1201-1272 updateShockWaveBuffer, the vertex fill only. The JS returns at once when no wave is live
    // and leaves its buffer as it was; nothing is drawn then, so the port's list is simply left empty.
    public void BuildQuads()
    {
        _quads.Clear();
        if (NumActive == 0)
        {
            return;
        }

        var vCount = 0;
        for (var i = 0; i < MaxNumber; i++)
        {
            if (Active[i] == 1)
            {
                double sx = X[i];
                double sy = Y[i];
                var halfs = 0.5 * (double)S[i];
                var intensity = I[i];

                _quads.Add(new ShockwaveVertex((float)(sx - halfs), (float)(sy + halfs), 0.0f, 0.0f, intensity));
                _quads.Add(new ShockwaveVertex((float)(sx + halfs), (float)(sy + halfs), 1.0f, 0.0f, intensity));
                _quads.Add(new ShockwaveVertex((float)(sx - halfs), (float)(sy - halfs), 0.0f, 1.0f, intensity));
                _quads.Add(new ShockwaveVertex((float)(sx + halfs), (float)(sy - halfs), 1.0f, 1.0f, intensity));

                vCount++;
                if (vCount == NumActive)
                {
                    break;
                }
            }
        }
    }
}
