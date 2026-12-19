using System.Collections.Immutable;
using System.Diagnostics;
using System.Numerics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.FourierTransforms;

namespace TensorSpace.Fourier.Benchmarks;

// T6.4 reproducible Release-mode benchmark evidence for the complete T6 Fourier surface.
//
// The program is measurement evidence, not a gate: no test asserts any elapsed time or
// allocation count, and no machine-dependent timing threshold exists anywhere in the
// repository. The raw stdout of this program is committed as
// TensorSpace/scripts/t6-4-fourier-benchmark-output.txt together with the environment
// header, the warm-up methodology and the median-of-measured-iterations rule printed there.
//
// The documented columns are the accepted preflight estimates of T6-IMPLEMENTATION-PLAN.md
// section 4 (work) and section 5 (memory), evaluated per operation: complex forward/inverse
// W_path(N) + 3N with 32N + 1024 radix-2 / 48N + 32m + 1024 Bluestein; real forward W_path(N) + 4N
// with the same inventory; real reconstruction W_path(N) + 9N with 24N + 1024 / 40N + 32m + 1024;
// shift 6N + 13 with 16N + 512; frequency axis 7N + 19 + 2U with 20N + 1024 (U = 6 sampling-unit
// characters for "second"). They are resource *estimates* - logical work units and an operation-owned
// additional-memory allowance - reported beside, never merged with, the measured allocation.
//
// The measured allocation is GC.GetAllocatedBytesForCurrentThread() around the operation. It counts
// managed allocations made by the calling thread only, so vendor per-thread temporaries allocated on
// other threads (MathNet CommonParallel) are outside the counted scope; the window also includes the
// closure indirection of the measured operation, while the timing/allocation harness arrays are
// allocated outside the window and the preceding GC.Collect calls are excluded. A negative
// estimate-minus-measurement difference therefore does NOT mean the preflight estimate was exceeded:
// cumulative calling-thread allocation and an operation-owned additional-memory allowance are different
// quantities and are not interchangeable.
//
// The symmetry-path section is corroborating evidence for F99, not an independent proof of zero
// allocations: it measures the differential allocation of reconstruction against the real forward and
// shows no growth proportional to the compared-pair count, which corroborates the source-level
// removal of the per-pair diagnostic string construction.
public sealed class FourierBenchmark
{
    // binary64 unit roundoff 2^-53 and the predeclared T6 constants (T6-TEST-PLAN.md section 2).
    private const double UnitRoundoff = 1.1102230246251565e-16;
    private const int SingleTransformConstant = 64;
    private const int RoundTripConstant = 128;
    private const int RelativeReconstructionConstant = 256;

    private static readonly int[] Radix2Lengths = [1, 8, 64, 256, 1024, 4096, 16384];
    private static readonly int[] BluesteinLengths = [7, 12, 1000, 1023, 4095];
    private static readonly FourierNormalization[] Normalizations =
        [FourierNormalization.None, FourierNormalization.Backward, FourierNormalization.Forward, FourierNormalization.Orthonormal];

    public static void Run(bool reverseCases, int warmupCount, int measuredCount, int maxIterations, int memoryBudgetMegabytes, TimeSpan wallClockBudget)
    {
        int[] lengths = reverseCases
            ? [.. BluesteinLengths, .. Radix2Lengths]
            : [.. Radix2Lengths, .. BluesteinLengths];

        Console.WriteLine("kind,length,backend_path,internal_length,normalization,median_ms,throughput_ops_per_second,median_allocated_bytes,documented_work_estimate,documented_memory_estimate_bytes,estimate_minus_measured_difference_bytes,correctness");
        foreach (int length in lengths)
        {
            RunLength(length, warmupCount, measuredCount, maxIterations, memoryBudgetMegabytes, wallClockBudget);
        }

        Console.WriteLine();
        Console.WriteLine("symmetry-path allocation evidence (F99 corroboration: reconstruction allocation does not grow with the compared-pair count on the accepted path)");
        Console.WriteLine("kind,length,backend_path,internal_length,compared_pairs,reconstruct_measured_bytes,forward_real_measured_bytes,forward_real_expansion_bytes,reconstruct_minus_forward_real_plus_expansion,bytes_per_compared_pair,documented_reconstruction_memory_estimate_bytes,reconstruct_measured_minus_estimate,verdict");
        foreach (int length in lengths)
        {
            if (length < 8)
            {
                continue;
            }

            RunSymmetryPathAllocation(length, warmupCount, measuredCount, maxIterations, memoryBudgetMegabytes, wallClockBudget);
        }
    }

    private static void RunLength(
        int length,
        int warmupCount,
        int measuredCount,
        int maxIterations,
        int memoryBudgetMegabytes,
        TimeSpan wallClockBudget)
    {
        NumericContext context = new NumericContext(budget: new NumericBudget(
            maxIterations,
            memoryBudgetMegabytes,
            wallClockBudget));

        double[] signal = SignalOfLength(length);
        Complex[] expanded = new Complex[length];
        for (int index = 0; index < length; index++)
        {
            expanded[index] = new Complex(signal[index], 0d);
        }

        FourierTransform service = new FourierTransform();
        FourierRealReconstructor reconstructor = new FourierRealReconstructor();
        FourierShift shift = new FourierShift();
        FourierFrequencyUtility frequencyUtility = new FourierFrequencyUtility();

        foreach (FourierNormalization normalization in length <= 64 ? Normalizations : [FourierNormalization.Backward])
        {
            FourierTransformResult forward = service.Forward(expanded, normalization, context).Value;
            WriteMeasurement("forward-complex", length, normalization, warmupCount, measuredCount,
                WorkPath(length) + (3L * length),
                MemoryComplex(length),
                () => service.Forward(expanded, normalization, context).Value,
                VerifyForward(signal, forward));

            FourierTransformResult realForward = service.ForwardReal(signal, normalization, context).Value;
            WriteMeasurement("forward-real", length, normalization, warmupCount, measuredCount,
                WorkPath(length) + (4L * length),
                MemoryComplex(length),
                () => service.ForwardReal(signal, normalization, context).Value,
                VerifyForward(signal, realForward));

            FourierTransformResult inverse = service.Inverse(forward.Coefficient.AsSpan(), normalization, context).Value;
            WriteMeasurement("inverse", length, normalization, warmupCount, measuredCount,
                WorkPath(length) + (3L * length),
                MemoryComplex(length),
                () => service.Inverse(forward.Coefficient.AsSpan(), normalization, context).Value,
                VerifyRoundTrip(signal, forward, inverse));

            FourierRealReconstructionResult reconstructed = reconstructor.Reconstruct(
                realForward.Coefficient.AsSpan(), normalization, context).Value;
            WriteMeasurement("reconstruct", length, normalization, warmupCount, measuredCount,
                WorkPath(length) + (9L * length),
                MemoryReconstruction(length),
                () => reconstructor.Reconstruct(realForward.Coefficient.AsSpan(), normalization, context).Value,
                VerifyReconstruction(signal, realForward, reconstructed));

            FourierShiftResult shifted = shift.Shift(forward.Coefficient.AsSpan(), context).Value;
            WriteMeasurement("shift", length, normalization, warmupCount, measuredCount,
                WorkPermutation(length),
                MemoryPermutation(length),
                () => shift.Shift(forward.Coefficient.AsSpan(), context).Value,
                VerifyShift(forward.Coefficient, shifted, shift));

            FourierFrequencyAxis axis = frequencyUtility.ResolveFrequencyAxis(length, 0.5d, "second", context).Value;
            WriteMeasurement("frequency-axis", length, normalization, warmupCount, measuredCount,
                WorkFrequencyAxis(length, "second".Length),
                MemoryFrequencyAxis(length),
                () => frequencyUtility.ResolveFrequencyAxis(length, 0.5d, "second", context).Value,
                VerifyAxis(axis));
        }
    }

    private static void RunSymmetryPathAllocation(
        int length,
        int warmupCount,
        int measuredCount,
        int maxIterations,
        int memoryBudgetMegabytes,
        TimeSpan wallClockBudget)
    {
        NumericContext context = new NumericContext(budget: new NumericBudget(
            maxIterations,
            memoryBudgetMegabytes,
            wallClockBudget));
        double[] signal = SignalOfLength(length);
        FourierTransform service = new FourierTransform();
        FourierRealReconstructor reconstructor = new FourierRealReconstructor();

        FourierTransformResult realForward = service.ForwardReal(signal, FourierNormalization.Backward, context).Value;
        (_, long forwardRealBytes) = Measure(warmupCount, measuredCount,
            () => service.ForwardReal(signal, FourierNormalization.Backward, context).Value);
        (_, long reconstructBytes) = Measure(warmupCount, measuredCount,
            () => reconstructor.Reconstruct(realForward.Coefficient.AsSpan(), FourierNormalization.Backward, context).Value);

        int pairs = (length / 2) + 1;
        long expansion = 8L * length;
        long residual = (reconstructBytes - forwardRealBytes) + expansion;
        long estimate = MemoryReconstruction(length);
        Console.WriteLine(string.Join(",",
            "symmetry-path-allocation",
            length,
            realForward.BackendPath.ToString().ToLowerInvariant(),
            realForward.InternalTransformLength,
            pairs,
            reconstructBytes,
            forwardRealBytes,
            expansion,
            residual,
            residual / pairs,
            estimate,
            reconstructBytes - estimate,
            residual <= 4096L
                ? "corroborates F99: no allocation growth proportional to the compared-pair count"
                : "unexpected growth proportional to the compared-pair count; investigate"));
    }

    // Documented preflight work row W_path(N) of T6-IMPLEMENTATION-PLAN.md section 4.
    private static long WorkPath(int length)
    {
        if (IsPowerOfTwo(length))
        {
            return (long)length * (CeilingLog2(length) + 3L);
        }

        long internalLength = CeilingToPowerOfTwo((2L * length) - 1L);
        return (3L * internalLength * (CeilingLog2(internalLength) + 1L)) + (4L * length) + (3L * internalLength) + 4L;
    }

    // Accepted operation-owned memory inventories, T6-IMPLEMENTATION-PLAN.md section 5.
    private static long MemoryComplex(int length)
    {
        return IsPowerOfTwo(length)
            ? (32L * length) + 1024L
            : (48L * length) + (32L * CeilingToPowerOfTwo((2L * length) - 1L)) + 1024L;
    }

    private static long MemoryReconstruction(int length)
    {
        return IsPowerOfTwo(length)
            ? (24L * length) + 1024L
            : (40L * length) + (32L * CeilingToPowerOfTwo((2L * length) - 1L)) + 1024L;
    }

    private static long MemoryFrequencyAxis(int length)
    {
        return (20L * length) + 1024L;
    }

    private static long MemoryPermutation(int length)
    {
        return (16L * length) + 512L;
    }

    private static long WorkPermutation(int length)
    {
        return (6L * length) + 13L;
    }

    private static long WorkFrequencyAxis(int length, int samplingUnitCharacters)
    {
        return checked(checked(7L * length) + checked(19L + checked(2L * samplingUnitCharacters)));
    }

    private static bool IsPowerOfTwo(int value)
    {
        return value > 0 && (value & (value - 1)) == 0;
    }

    // ceil(log2 v) as the bit count of v - 1, so ceil(log2 1) = 0.
    private static long CeilingLog2(long value)
    {
        long remaining = value - 1L;
        long log = 0L;
        while (remaining != 0L)
        {
            remaining >>>= 1;
            log++;
        }

        return log;
    }

    private static long CeilingToPowerOfTwo(long value)
    {
        return 1L << (int)CeilingLog2(value);
    }

    private static int StageCount(int length, int internalTransformLength)
    {
        int levels = (int)CeilingLog2((long)internalTransformLength + 1L);
        return internalTransformLength == length ? levels : levels + 1;
    }

    private static double[] SignalOfLength(int length)
    {
        double[] signal = new double[length];
        for (int index = 0; index < length; index++)
        {
            signal[index] = (((index % 5) - 2d) * (1d + (index % 3))) + (0.125d * (index % 4));
        }

        return signal;
    }

    private static double MaxModulus(double[] signal)
    {
        double modulus = 0d;
        foreach (double value in signal)
        {
            modulus = double.Max(modulus, double.Abs(value));
        }

        return modulus;
    }

    private static string VerifyForward(double[] signal, FourierTransformResult result)
    {
        double magnitude = MaxModulus(signal);
        double bound = SingleTransformConstant * UnitRoundoff
            * StageCount(result.Length, result.InternalTransformLength)
            * result.ScaleFactor * result.Length * magnitude;

        double sum = 0d;
        foreach (double value in signal)
        {
            sum += value;
        }

        double dcError = double.Abs(result.Coefficient[0].Real - (result.ScaleFactor * sum));
        bool finite = true;
        foreach (Complex coefficient in result.Coefficient)
        {
            finite = finite && double.IsFinite(coefficient.Real) && double.IsFinite(coefficient.Imaginary);
        }

        double symmetry = 0d;
        for (int bin = 1; bin <= result.Length / 2; bin++)
        {
            int partner = result.Length - bin;
            symmetry = double.Max(symmetry, double.Abs(result.Coefficient[bin].Real - result.Coefficient[partner].Real));
            symmetry = double.Max(symmetry, double.Abs(result.Coefficient[bin].Imaginary + result.Coefficient[partner].Imaginary));
        }

        double symmetryBound = 2d * SingleTransformConstant * UnitRoundoff
            * StageCount(result.Length, result.InternalTransformLength)
            * result.ScaleFactor * result.Length * magnitude;

        return finite && dcError <= bound && symmetry <= symmetryBound
            ? "DC sum and conjugate symmetry inside the predeclared model"
            : "rejected: DC, finiteness or conjugate symmetry outside the predeclared model";
    }

    private static string VerifyRoundTrip(double[] signal, FourierTransformResult forward, FourierTransformResult inverse)
    {
        double magnitude = MaxModulus(signal);
        double beta = forward.ScaleFactor * inverse.ScaleFactor * inverse.Length;
        double bound = RoundTripConstant * UnitRoundoff
            * StageCount(inverse.Length, inverse.InternalTransformLength)
            * double.Abs(beta) * double.Sqrt((double)inverse.Length) * magnitude;

        double worst = 0d;
        for (int index = 0; index < inverse.Length; index++)
        {
            worst = double.Max(worst, double.Abs(inverse.Coefficient[index].Real - (beta * signal[index])));
            worst = double.Max(worst, double.Abs(inverse.Coefficient[index].Imaginary));
        }

        return worst <= bound
            ? "forward-then-inverse round trip inside the predeclared per-element model"
            : "rejected: round trip outside the predeclared model";
    }

    private static string VerifyReconstruction(double[] signal, FourierTransformResult realForward, FourierRealReconstructionResult reconstructed)
    {
        double beta = realForward.ScaleFactor * reconstructed.ScaleFactor * reconstructed.Length;
        double expectedSquared = 0d;
        double errorSquared = 0d;
        for (int index = 0; index < reconstructed.Length; index++)
        {
            double expected = beta * signal[index];
            expectedSquared += expected * expected;
            double error = reconstructed.Value[index] - expected;
            errorSquared += error * error;
        }

        double relativeError = errorSquared <= 0d ? 0d : double.Sqrt(errorSquared / expectedSquared);
        double bound = RelativeReconstructionConstant * UnitRoundoff
            * StageCount(reconstructed.Length, reconstructed.Backend.InternalTransformLength);

        return relativeError <= bound
            ? "real reconstruction inside the beta-invariant relative model"
            : "rejected: reconstruction outside the predeclared model";
    }

    private static string VerifyShift(ImmutableArray<Complex> input, FourierShiftResult shifted, FourierShift shift)
    {
        FourierShiftResult restored = shift.InverseShift(shifted.Coefficient.AsSpan(), new NumericContext()).Value;
        bool identical = restored.Length == input.Length;
        for (int index = 0; index < input.Length && identical; index++)
        {
            identical = System.BitConverter.DoubleToInt64Bits(restored.Coefficient[index].Real)
                == System.BitConverter.DoubleToInt64Bits(input[index].Real)
                && System.BitConverter.DoubleToInt64Bits(restored.Coefficient[index].Imaginary)
                == System.BitConverter.DoubleToInt64Bits(input[index].Imaginary);
        }

        return identical
            ? "coefficient bits permuted bijectively and Shift composes with InverseShift to identity"
            : "rejected: permutation or metadata inconsistent";
    }

    private static string VerifyAxis(FourierFrequencyAxis axis)
    {
        if (axis.Frequency[0] != 0d)
        {
            return "rejected: DC coordinate is not +0.0";
        }

        for (int index = 0; index < axis.Length; index++)
        {
            if (axis.Frequency[index] != axis.SignedIndex[index] * axis.FrequencyResolution)
            {
                return "rejected: coordinate is not signed index times resolution";
            }
        }

        return "coordinates equal signed index times the resolution bitwise";
    }

    private static void WriteMeasurement(
        string kind,
        int length,
        FourierNormalization normalization,
        int warmupCount,
        int measuredCount,
        long documentedWorkEstimate,
        long documentedMemoryEstimate,
        Func<object> operation,
        string correctness)
    {
        (double medianMilliseconds, long medianAllocatedBytes) = Measure(warmupCount, measuredCount, operation);
        double throughput = medianMilliseconds > 0d ? 1_000d / medianMilliseconds : double.PositiveInfinity;
        Console.WriteLine(string.Join(",",
            kind,
            length,
            BackendName(length),
            InternalLength(length),
            normalization.ToString().ToLowerInvariant(),
            medianMilliseconds.ToString("F3", System.Globalization.CultureInfo.InvariantCulture),
            throughput.ToString("F0", System.Globalization.CultureInfo.InvariantCulture),
            medianAllocatedBytes,
            documentedWorkEstimate.ToString(System.Globalization.CultureInfo.InvariantCulture),
            documentedMemoryEstimate.ToString(System.Globalization.CultureInfo.InvariantCulture),
            (documentedMemoryEstimate - medianAllocatedBytes).ToString(System.Globalization.CultureInfo.InvariantCulture),
            correctness));
    }

    private static string BackendName(int length)
    {
        return IsPowerOfTwo(length) ? "radix2" : "bluestein";
    }

    private static int InternalLength(int length)
    {
        return IsPowerOfTwo(length) ? length : (int)CeilingToPowerOfTwo((2L * length) - 1L);
    }

    // Warm-up then median of measured iterations, with the per-iteration managed allocation.
    private static (double MedianMilliseconds, long MedianAllocatedBytes) Measure(
        int warmupCount,
        int measuredCount,
        Func<object> operation)
    {
        for (int iteration = 0; iteration < warmupCount; iteration++)
        {
            GC.KeepAlive(operation());
        }

        double[] elapsedMilliseconds = new double[measuredCount];
        long[] allocatedBytes = new long[measuredCount];
        for (int iteration = 0; iteration < measuredCount; iteration++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            Stopwatch stopwatch = Stopwatch.StartNew();
            object result = operation();
            stopwatch.Stop();
            allocatedBytes[iteration] = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
            elapsedMilliseconds[iteration] = stopwatch.Elapsed.TotalMilliseconds;
            GC.KeepAlive(result);
        }

        Array.Sort(elapsedMilliseconds);
        Array.Sort(allocatedBytes);
        return (elapsedMilliseconds[measuredCount / 2], allocatedBytes[measuredCount / 2]);
    }
}
