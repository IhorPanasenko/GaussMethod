using System.Diagnostics;

// === КОНФІГУРАЦІЯ ===
const int N = 3000;

// Глобальні матриці
double[,] matrixSeq;
double[,] matrixPar_F;    // 1. Parallel Fwd
double[,] matrixPar_FB_PLINQ; // 2. Parallel Fwd + PLINQ Back
double[,] matrixPar_FB_Manual; // 3. Parallel Fwd + Manual Back

// === 1. ГЕНЕРАЦІЯ СИСТЕМИ ===
void GenerateSystem()
{
    Console.WriteLine($"Generating {N}x{N} matrix...");
    matrixSeq = new double[N, N + 1];
    var rand = new Random(123);

    for (int i = 0; i < N; i++)
    {
        double rowSum = 0.0;
        for (int j = 0; j < N; j++)
        {
            double val = rand.NextDouble() * 2000.0 - 1000.0;
            matrixSeq[i, j] = val;
            rowSum += Math.Abs(val);
        }
        matrixSeq[i, i] = rowSum + rand.NextDouble() + 10.0;
        matrixSeq[i, N] = rand.NextDouble() * 2000.0 - 1000.0;
    }

    // Клонуємо матрицю для всіх трьох паралельних методів
    matrixPar_F = (double[,])matrixSeq.Clone();
    matrixPar_FB_PLINQ = (double[,])matrixSeq.Clone();
    matrixPar_FB_Manual = (double[,])matrixSeq.Clone();
    Console.WriteLine("Generation complete.");
}

// === 2. ПОСЛІДОВНИЙ АЛГОРИТМ ===
double SolveSequential(double[,] matrix)
{
    var sw = Stopwatch.StartNew();
    // 1. Прямий хід
    for (int k = 0; k < N - 1; k++)
    {
        for (int i = k + 1; i < N; i++)
        {
            double factor = matrix[i, k] / matrix[k, k];
            for (int j = k; j < N + 1; j++)
            {
                matrix[i, j] -= factor * matrix[k, j];
            }
        }
    }
    // 2. Зворотній хід
    double[] x = new double[N];
    for (int i = N - 1; i >= 0; i--)
    {
        double sum = 0.0;
        for (int j = i + 1; j < N; j++)
        {
            sum += matrix[i, j] * x[j];
        }
        x[i] = (matrix[i, N] - sum) / matrix[i, i];
    }
    sw.Stop();
    return sw.Elapsed.TotalSeconds;
}

// === 3. ПАРАЛЕЛЬНИЙ (ТІЛЬКИ ПРЯМИЙ ХІД) ===
double SolveParallel_ForwardOnly(double[,] matrix)
{
    var sw = Stopwatch.StartNew();
    // 1. Прямий хід (Паралельний)
    for (int k = 0; k < N - 1; k++)
    {
        Parallel.For(k + 1, N, i =>
        {
            double factor = matrix[i, k] / matrix[k, k];
            for (int j = k; j < N + 1; j++)
            {
                matrix[i, j] -= factor * matrix[k, j];
            }
        });
    }
    // 2. Зворотній хід (Послідовний)
    double[] x = new double[N];
    for (int i = N - 1; i >= 0; i--)
    {
        double sum = 0.0;
        for (int j = i + 1; j < N; j++)
        {
            sum += matrix[i, j] * x[j];
        }
        x[i] = (matrix[i, N] - sum) / matrix[i, i];
    }
    sw.Stop();
    return sw.Elapsed.TotalSeconds;
}

// === 4. ПАРАЛЕЛЬНИЙ (ПРЯМИЙ + PLINQ ЗВОРОТНІЙ ХІД) ===
double SolveParallel_WithPLINQBackSub(double[,] matrix)
{
    var sw = Stopwatch.StartNew();
    // 1. Прямий хід (Паралельний)
    for (int k = 0; k < N - 1; k++)
    {
        Parallel.For(k + 1, N, i =>
        {
            double factor = matrix[i, k] / matrix[k, k];
            for (int j = k; j < N + 1; j++)
            {
                matrix[i, j] -= factor * matrix[k, j];
            }
        });
    }
    // 2. Зворотній хід (PLINQ)
    double[] x = new double[N];
    for (int i = N - 1; i >= 0; i--)
    {
        var indices = Enumerable.Range(i + 1, N - (i + 1));
        double sum = indices.AsParallel()
                            .Select(j => matrix[i, j] * x[j])
                            .Sum();
        x[i] = (matrix[i, N] - sum) / matrix[i, i];
    }
    sw.Stop();
    return sw.Elapsed.TotalSeconds;
}

// === 5. ПАРАЛЕЛЬНИЙ (ПРЯМИЙ + "РУЧНИЙ" ЗВОРОТНІЙ ХІД) (НОВИЙ) ===
double SolveParallel_WithManualBackSub(double[,] matrix)
{
    var sw = Stopwatch.StartNew();

    // 1. Прямий хід (Паралельний)
    for (int k = 0; k < N - 1; k++)
    {
        Parallel.For(k + 1, N, i =>
        {
            double factor = matrix[i, k] / matrix[k, k];
            for (int j = k; j < N + 1; j++)
            {
                matrix[i, j] -= factor * matrix[k, j];
            }
        });
    }

    // 2. Зворотній хід ("Ручний" паралельний)
    double[] x = new double[N];
    int numThreads = Environment.ProcessorCount;

    double[] partialSums = new double[numThreads];

    for (int i = N - 1; i >= 0; i--)
    {
        int numElements = N - (i + 1);
        double totalSum = 0.0;

        if (numElements < 499)
        {
            for (int j = i + 1; j < N; j++)
            {
                totalSum += matrix[i, j] * x[j];
            }
        }
        else
        {
            int elementsPerThread = numElements / numThreads;
            int remainder = numElements % numThreads;

            Parallel.For(0, numThreads, p =>
            {
                double localSum = 0.0;
                int start = i + 1 + p * elementsPerThread + Math.Min(p, remainder);
                int end = start + elementsPerThread + (p < remainder ? 1 : 0);

                for (int j = start; j < end; j++)
                {
                    localSum += matrix[i, j] * x[j];
                }
                partialSums[p] = localSum;
            });

            for (int p = 0; p < numThreads; p++)
            {
                totalSum += partialSums[p];
            }
        }

        x[i] = (matrix[i, N] - totalSum) / matrix[i, i];
    }
    sw.Stop();
    return sw.Elapsed.TotalSeconds;
}


// === 6. ВИКОНАННЯ ТА ОБЧИСЛЕННЯ ===

Console.WriteLine($"Starting Gaussian elimination for N = {N}");
int processorCount = Environment.ProcessorCount;
Console.WriteLine($"Logical processors available: {processorCount}");

GenerateSystem();

Console.WriteLine("Running sequential algorithm...");
double timeSeq = SolveSequential(matrixSeq);

Console.WriteLine("Running parallel (Forward Only)...");
double timePar_F = SolveParallel_ForwardOnly(matrixPar_F);

Console.WriteLine("Running parallel (Forward + PLINQ Back)...");
double timePar_FB_PLINQ = SolveParallel_WithPLINQBackSub(matrixPar_FB_PLINQ);

Console.WriteLine("Running parallel (Forward + Manual Back)...");
double timePar_FB_Manual = SolveParallel_WithManualBackSub(matrixPar_FB_Manual);

// Розрахунок метрик
double speedup_F = timeSeq / timePar_F;
double efficiency_F = speedup_F / processorCount;

double speedup_FB_PLINQ = timeSeq / timePar_FB_PLINQ;
double efficiency_FB_PLINQ = speedup_FB_PLINQ / processorCount;

double speedup_FB_Manual = timeSeq / timePar_FB_Manual;
double efficiency_FB_Manual = speedup_FB_Manual / processorCount;

// Виведення результатів
Console.WriteLine("\n" + new string('-', 60));
Console.WriteLine($"--- Results (N = {N}x{N}, {processorCount} cores) ---");
Console.WriteLine($"Sequential time (T1):               {timeSeq:F5} sec.");
Console.WriteLine($"Parallel (Forward) time (Tp_F):       {timePar_F:F5} sec.");
Console.WriteLine($"Parallel (Fwd+PLINQ Back) (Tp_PLINQ): {timePar_FB_PLINQ:F5} sec.");
Console.WriteLine($"Parallel (Fwd+Manual Back) (Tp_MAN):  {timePar_FB_Manual:F5} sec.");
Console.WriteLine(new string('-', 60));
Console.WriteLine($"Speedup (Forward only):           {speedup_F:F5} (Eff: {efficiency_F:P2})");
Console.WriteLine($"Speedup (Forward + PLINQ):        {speedup_FB_PLINQ:F5} (Eff: {efficiency_FB_PLINQ:P2})");
Console.WriteLine($"Speedup (Forward + Manual):       {speedup_FB_Manual:F5} (Eff: {efficiency_FB_Manual:P2})");
Console.WriteLine(new string('-', 60));