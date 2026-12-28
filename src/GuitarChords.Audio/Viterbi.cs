namespace GuitarChords.Audio;

public static class Viterbi
{
    /// <summary>
    /// Most likely state path for an HMM whose transitions only distinguish "stay" from "switch"
    /// (every switch is equally likely). Scores are log-probabilities.
    /// </summary>
    public static int[] Decode(double[][] logEmissions, double stayLogProb, double switchLogProb)
    {
        int frames = logEmissions.Length;
        if (frames == 0) return [];
        int states = logEmissions[0].Length;

        var score = (double[])logEmissions[0].Clone();
        var next = new double[states];
        var backPointers = new int[frames][];

        for (int t = 1; t < frames; t++)
        {
            int best = 0;
            for (int s = 1; s < states; s++) if (score[s] > score[best]) best = s;

            var bp = new int[states];
            for (int s = 0; s < states; s++)
            {
                double stay = score[s] + stayLogProb;
                // The best switch comes from the best other state.
                int from = best;
                if (from == s)
                {
                    from = s == 0 ? 1 : 0;
                    for (int o = 0; o < states; o++) if (o != s && score[o] > score[from]) from = o;
                }
                double move = score[from] + switchLogProb;

                if (stay >= move) { next[s] = stay; bp[s] = s; }
                else { next[s] = move; bp[s] = from; }
                next[s] += logEmissions[t][s];
            }
            backPointers[t] = bp;
            (score, next) = (next, score);
        }

        var path = new int[frames];
        int last = 0;
        for (int s = 1; s < states; s++) if (score[s] > score[last]) last = s;
        path[frames - 1] = last;
        for (int t = frames - 1; t > 0; t--) path[t - 1] = backPointers[t][path[t]];
        return path;
    }
}
