namespace OreBench;

/// <summary>1トランザクション分の実計算(倍精度の行列積)。スレッドごとに1つ持つ。</summary>
sealed class MatrixKernel
{
    const int N = 48;
    readonly double[] _a = new double[N * N], _b = new double[N * N], _c = new double[N * N];

    public MatrixKernel(int seed)
    {
        var rng = new Random(seed);
        for (int i = 0; i < _a.Length; i++) { _a[i] = rng.NextDouble(); _b[i] = rng.NextDouble(); }
    }

    /// <summary>計算結果を返す。呼び出し側が使うことで、計算ごと最適化で消えるのを防ぐ。</summary>
    public double Run()
    {
        Array.Clear(_c);
        for (int i = 0; i < N; i++)
            for (int k = 0; k < N; k++)
            {
                double x = _a[i * N + k];
                for (int j = 0; j < N; j++) _c[i * N + j] += x * _b[k * N + j];
            }
        _a[0] = _c[N + 1] % 1.0; // 次回の入力を変える
        return _c[^1];
    }
}
