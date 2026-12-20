using System.Collections.Immutable;
using System.Numerics;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.FourierTransforms;

namespace TensorSpace.Fourier.NumericalDiagnostics;

// T6.4-R2 reproducible numerical diagnostic for the documented Bluestein accuracy limitation.
//
// This program is measurement evidence, not a regression gate. It re-measures the three
// previously reported closed-form sinusoid counterexamples on the Bluestein path and reports,
// for each of them, the transform length, the padded internal length, the stage count, the
// input magnitude, the worst coefficient index under the established comparison convention,
// the expected and actual coefficients there, the absolute error, the original predeclared
// acceptance threshold, the error-to-threshold ratio and whether the observed error exceeds
// that threshold. A known model overrun is a reported measurement: it is not a test failure,
// it does not gate anything, and no tolerance, constant or production code path is changed
// here. An execution failure (a failed NumericResult) is reported separately and distinctly,
// because it is not a numerical-model overrun.
//
// The actual binary64 input component bit patterns are exported on stdout so that an
// independent arbitrary-precision reference can evaluate the identical fixture inputs
// without re-deriving them from a transcendental library.
//
// Substituting the padded internal length m into the same error model is a diagnostic
// observation only: it is not a proven numerical bound for the Bluestein chirp
// convolution, and no such bound is claimed here.
public sealed class BluesteinLimitationProbe
{
    // binary64 unit roundoff u = 2^-53 and the predeclared single-transform constant C1 = 64
    // (T6-TEST-PLAN.md section 2). Neither value is tuned here.
    private const double UnitRoundoff = 1.1102230246251565e-16;
    private const int SingleTransformConstant = 64;

    // The three counterexamples of the accepted record, plus the same fixture at frequency 1
    // as an informational control that stays inside the accepted model.
    private static readonly int[] ScenarioLengths = [1023, 4095, 4095];
    private static readonly int[] ScenarioFrequencies = [1022, 0, 4094];
    private static readonly int[] ControlLengths = [1023, 4095, 4095];
    private static readonly int[] ControlFrequencies = [1, 1, 1];

    public static bool Run()
    {
        Console.WriteLine("scenarios (transform length N, frequency f, normalization None):");
        Console.WriteLine("  N=1023 f=1022 | N=4095 f=0 | N=4095 f=4094");
        Console.WriteLine("fixture rule: x[n] = (cos(a), sin(a)) with a = fl(2*pi*fl((n*f) mod N)/N),");
        Console.WriteLine("  the same rule the accepted test reference uses.");
        Console.WriteLine("comparison convention: max over bins of max(|real difference|, |imaginary difference|).");
        Console.WriteLine();

        bool executionFailures = false;
        int overruns = 0;
        for (int index = 0; index < ScenarioLengths.Length; index++)
        {
            int status = RunScenario(ScenarioLengths[index], ScenarioFrequencies[index], false);
            if (status == 1)
            {
                overruns++;
            }

            executionFailures |= status == 2;
            RunScenario(ControlLengths[index], ControlFrequencies[index], true);
        }

        Console.WriteLine();
        Console.WriteLine($"verdict summary: {ScenarioLengths.Length} scenarios measured,");
        Console.WriteLine($"  {overruns} of them exceed the original predeclared threshold and are reported as");
        Console.WriteLine("  numerical-model overruns (measurements, not gate failures);");
        Console.WriteLine("  no scenario reported an execution failure unless stated above.");
        Console.WriteLine("The probe gates nothing: no test asserts these figures and the CI gate does not");
        Console.WriteLine("consume this artefact. No tolerance, constant, production path or public signature");
        Console.WriteLine("is changed here; the accepted Bluestein accuracy limitation is recorded as accepted");
        Console.WriteLine("by the architect, with further improvement deferred.");
        return executionFailures;
    }

    // 0 = measured within the model, 1 = measured model overrun, 2 = execution failure.
    private static int RunScenario(int length, int frequency, bool informational)
    {
        Complex[] input = ComplexExponential(length, frequency);
        Complex[] expected = ClosedFormImpulse(length, frequency);

        NumericContext context = new NumericContext(budget: new NumericBudget(int.MaxValue, 512, TimeSpan.FromMinutes(2)));
        NumericResult<FourierTransformResult> result = new FourierTransform().Forward(input, FourierNormalization.None, context);
        if (!result.IsSuccess)
        {
            Console.WriteLine($"scenario N={length}, f={frequency}: EXECUTION FAILURE {result.ErrorCode}: {result.ErrorMessage}");
            Console.WriteLine("  an execution failure is not a numerical-model overrun; the scenario is reported and skipped.");
            return 2;
        }

        FourierTransformResult transform = result.Value;
        ImmutableArray<Complex> actual = transform.Coefficient;
        int internalLength = transform.InternalTransformLength;
        int stages = StageCount(length, internalLength);
        double magnitude = MaxComplexModulus(input);
        double scale = transform.ScaleFactor;
        double threshold = SingleTransformConstant * UnitRoundoff * stages * double.Abs(scale) * length * magnitude;

        double error = 0d;
        int worst = 0;
        for (int index = 0; index < length; index++)
        {
            double real = double.Abs(actual[index].Real - expected[index].Real);
            double imaginary = double.Abs(actual[index].Imaginary - expected[index].Imaginary);
            double element = double.Max(real, imaginary);
            if (element > error)
            {
                error = element;
                worst = index;
            }
        }

        double ratio = error / threshold;
        bool exceeds = error > threshold;

        Console.WriteLine($"scenario N={length}, f={frequency}, normalization None"
            + (informational ? " (informational control, not one of the reported counterexamples)" : string.Empty));
        Console.WriteLine($"  backend path {(internalLength == length ? "radix2" : "bluestein")}, internal m={internalLength}, stage count L={stages}");
        Console.WriteLine($"  input magnitude M (maximum complex modulus) = {magnitude} ({HexOf(magnitude)})");
        Console.WriteLine($"  published scale factor = {scale} ({HexOf(scale)})");
        Console.WriteLine($"  worst coefficient index = {worst} (signed {SignedIndex(worst, length)})");
        Console.WriteLine($"  expected coefficient there = {expected[worst].Real} + {expected[worst].Imaginary}i"
            + $" (real {HexOf(expected[worst].Real)}, imag {HexOf(expected[worst].Imaginary)})");
        Console.WriteLine($"  actual coefficient there   = {actual[worst].Real} + {actual[worst].Imaginary}i"
            + $" (real {HexOf(actual[worst].Real)}, imag {HexOf(actual[worst].Imaginary)})");
        Console.WriteLine($"  absolute error (established convention) = {error} ({HexOf(error)})");
        Console.WriteLine($"  predeclared threshold C1*u*L*|alpha|*N*M = {threshold} ({HexOf(threshold)})");
        Console.WriteLine($"  error-to-threshold ratio = {ratio}");
        Console.WriteLine($"  exceeds the predeclared threshold: {(exceeds ? "yes" : "no")}");

        if (internalLength != length)
        {
            int internalStages = StageCount(internalLength, internalLength);
            double modelAtInternal = SingleTransformConstant * UnitRoundoff * internalStages * double.Abs(scale) * internalLength * magnitude;
            Console.WriteLine($"  diagnostic observation only: the same model with the internal stage count L(m)"
                + $" and m substituted gives {modelAtInternal} and a ratio {error / modelAtInternal}; this is not a");
            Console.WriteLine("  proven bound for the Bluestein chirp convolution and no bound is claimed from it.");
            double modelAtInternalWithTransformStages = SingleTransformConstant * UnitRoundoff * stages * internalLength * magnitude;
            Console.WriteLine($"  diagnostic observation only: the same model with the transform stage count L(N)"
                + $" and m substituted gives {modelAtInternalWithTransformStages} and a ratio"
                + $" {error / modelAtInternalWithTransformStages}; again this is an observation, not a bound.");
        }

        Console.WriteLine($"  verdict: {(exceeds ? "MODEL OVERRUN (reported measurement, not a gate failure)" : "WITHIN MODEL")}");
        Console.WriteLine();
        if (!informational)
        {
            ExportInputBitPatterns(input);
            Console.WriteLine();
        }

        return exceeds ? 1 : 0;
    }

    // Fixed-width 16-hex-digit patterns in index order, with no separator, so an independent
    // reference can rebuild the identical binary64 fixture inputs. A scenario whose components
    // are all identical is stated once with its count instead of repeating the pattern.
    private static void ExportInputBitPatterns(Complex[] input)
    {
        Console.Write("  input_bit_patterns_real (index order, 16 hex digits per component, no separator): ");
        ExportStream(input, true);
        Console.WriteLine();
        Console.Write("  input_bit_patterns_imag (index order, 16 hex digits per component, no separator): ");
        ExportStream(input, false);
        Console.WriteLine();
        long checksum = 0L;
        foreach (Complex element in input)
        {
            checksum += DoubleBits(element.Real) + DoubleBits(element.Imaginary);
        }

        Console.WriteLine($"  input_bit_patterns_count = {input.Length} complex values ({2 * input.Length} components)"
            + $"; bit-stream checksum (wrapping sum of the 64-bit patterns) = {checksum}");
    }

    private static void ExportStream(Complex[] input, bool realComponent)
    {
        long first = realComponent ? DoubleBits(input[0].Real) : DoubleBits(input[0].Imaginary);
        bool uniform = true;
        foreach (Complex element in input)
        {
            long bits = realComponent ? DoubleBits(element.Real) : DoubleBits(element.Imaginary);
            if (bits != first)
            {
                uniform = false;
                break;
            }
        }

        if (uniform)
        {
            Console.Write($"all {input.Length} components identical: {first:x16} (repeated {input.Length} times)");
            return;
        }

        foreach (Complex element in input)
        {
            long bits = realComponent ? DoubleBits(element.Real) : DoubleBits(element.Imaginary);
            Console.Write($"{bits:x16}");
        }
    }

    private static Complex[] ComplexExponential(int length, int frequency)
    {
        Complex[] input = new Complex[length];
        for (int index = 0; index < length; index++)
        {
            double angle = 2d * Math.PI * (double)(((long)index * frequency) % length) / (double)length;
            input[index] = new Complex(Math.Cos(angle), Math.Sin(angle));
        }

        return input;
    }

    private static Complex[] ClosedFormImpulse(int length, int frequency)
    {
        Complex[] expected = new Complex[length];
        for (int index = 0; index < length; index++)
        {
            expected[index] = index == frequency ? new Complex((double)length, 0d) : new Complex(0d, 0d);
        }

        return expected;
    }

    private static double MaxComplexModulus(Complex[] input)
    {
        double modulus = 0d;
        foreach (Complex element in input)
        {
            double real = element.Real;
            double imaginary = element.Imaginary;
            double larger = double.Max(double.Abs(real), double.Abs(imaginary));
            double smaller = double.Min(double.Abs(real), double.Abs(imaginary));
            double ratio = larger == 0d ? 0d : smaller / larger;
            modulus = double.Max(modulus, larger == 0d ? 0d : larger * Math.Sqrt(1d + ratio * ratio));
        }

        return modulus;
    }

    private static int CeilingLog2(long value)
    {
        if (value <= 1)
        {
            return 0;
        }

        long remaining = value - 1;
        int log = 0;
        while (remaining != 0)
        {
            remaining >>= 1;
            log++;
        }

        return log;
    }

    private static int StageCount(int length, int internalTransformLength)
    {
        int levels = CeilingLog2((long)internalTransformLength + 1L);
        return internalTransformLength == length ? levels : levels + 1;
    }

    private static int SignedIndex(int index, int length)
    {
        return index <= (length - 1) / 2 ? index : index - length;
    }

    private static string HexOf(double value)
    {
        return "0x" + DoubleBits(value).ToString("x16");
    }

    // There is no bit-pattern intrinsic member on double at this language level, so the
    // IEEE-754 binary64 layout (sign | biased exponent | significand) is assembled arithmetically.
    // Every scaling step is an exact multiplication or division by two, so the pattern is bit-exact
    // for every finite input, which is all this probe ever produces.
    private static long DoubleBits(double value)
    {
        long signField = double.IsNegative(value) ? 1L << 63 : 0L;
        if (double.IsNaN(value))
        {
            return signField | 0x7FF8_0000_0000_0000L;
        }

        double magnitude = double.Abs(value);
        if (!double.IsFinite(magnitude))
        {
            return signField | 0x7FF0_0000_0000_0000L;
        }

        if (magnitude == 0d)
        {
            return signField;
        }

        double scaled = magnitude;
        int exponent = 0;
        while (scaled >= 2d)
        {
            scaled /= 2d;
            exponent++;
        }

        while (scaled < 1d)
        {
            scaled *= 2d;
            exponent--;
        }

        if (exponent >= -1022)
        {
            long significand = (long)((scaled - 1d) * 4503599627370496d);
            return signField | ((long)(exponent + 1023) << 52) | significand;
        }

        return signField | (long)(scaled * PowerOfTwo(exponent + 1074));
    }

    private static double PowerOfTwo(int exponent)
    {
        double factor = 1d;
        for (int step = 0; step < exponent; step++)
        {
            factor *= 2d;
        }

        return factor;
    }
}
