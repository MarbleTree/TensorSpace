using System.Collections.Immutable;
using System.Numerics;
using TensorSpace.SignalProcessing.FourierTransforms;

namespace TensorSpace.SignalProcessing.Tests.Fourier;

// Independent numerical references and the predeclared tolerance policy for the T6 Fourier tests.
// The references are direct O(N^2) DFT definitions; MathNet Fourier is never used as a reference.
public sealed class FourierReference
{
    // Predeclared engineering constants (T6-NUMERICAL-SPEC.md): C1 single transform, C2 round trip, C3 relative.
    public const double UnitEpsilon = 1.1102230246251565e-16;
    public const int SingleTransformConstant = 64;
    public const int RoundTripConstant = 128;
    public const int RelativeConstant = 256;
    public const int RelativeReconstructionConstant = 256;

    // Exact 2^-53, used to scale the 53-bit mantissa of splitmix64 into [0, 1).
    private const double UnitIntervalScale = 1d / 9007199254740992d;

    public static int CeilingLog2(long value)
    {
        if (value <= 1)
        {
            return 0;
        }

        long remaining = value - 1;
        int log = 0;
        while (remaining != 0)
        {
            remaining >>>= 1;
            log++;
        }

        return log;
    }

    public static double StageCount(int length, int internalTransformLength)
    {
        int levels = CeilingLog2((long)internalTransformLength + 1L);
        return internalTransformLength == length ? levels : levels + 1;
    }

    // Maximum complex modulus. Using the modulus (not the largest single component) makes the
    // norm bound ||x||_2 <= sqrt(N) * M exact to within rounding; the previous component-wise
    // convention required the looser sqrt(2N) factor (F35).
    public static double MaxComplexModulus(Complex[] input)
    {
        double modulus = 0d;
        foreach (Complex element in input)
        {
            modulus = double.Max(modulus, ComplexModulus(element));
        }

        return modulus;
    }

    public static double MaxComplexModulus(ImmutableArray<Complex> input)
    {
        double modulus = 0d;
        foreach (Complex element in input)
        {
            modulus = double.Max(modulus, ComplexModulus(element));
        }

        return modulus;
    }

    // Overflow-safe hypot: no intermediate squaring of a large component.
    private static double ComplexModulus(Complex element)
    {
        double real = double.Abs(element.Real);
        double imaginary = double.Abs(element.Imaginary);
        double largest = double.Max(real, imaginary);
        if (largest == 0d)
        {
            return 0d;
        }

        double ratio = double.Min(real, imaginary) / largest;
        return largest * double.Sqrt(1d + (ratio * ratio));
    }

    public static double AbsoluteErrorBound(int length, int internalTransformLength, double scale, double magnitude)
    {
        return SingleTransformConstant * UnitEpsilon * StageCount(length, internalTransformLength) * scale * length * magnitude;
    }

    public static double RoundTripErrorBound(int length, int internalTransformLength, double beta, double magnitude)
    {
        return RoundTripConstant * UnitEpsilon * StageCount(length, internalTransformLength) * double.Abs(beta)
            * double.Sqrt((double)length) * magnitude;
    }

    public static double RelativeErrorBound(int length, int internalTransformLength)
    {
        return RelativeConstant * UnitEpsilon * StageCount(length, internalTransformLength);
    }

    // Relative reconstruction error bound. The normwise round-trip model is
    // ||e_rt||_2 <= (c_f + c_i) * u * L * |beta| * ||x||_2 and the independent target is
    // expected = beta * x, so ||expected||_2 = |beta| * ||x||_2 and the |beta| factor cancels.
    // The measure is therefore beta-invariant and bounded by C * u * L, with C predeclared
    // (256, twice the accepted c_f + c_i = 128 round-trip constant) and never tuned to output.
    public static double RelativeReconstructionErrorBound(int length, int internalTransformLength)
    {
        return RelativeReconstructionConstant * UnitEpsilon * StageCount(length, internalTransformLength);
    }

    // Ideal mathematical normalization factors, derived from the requested modes only.
    public static double IdealScaleFactor(FourierNormalization normalization, FourierDirection direction, int length)
    {
        double reciprocalLength = 1d / (double)length;
        return normalization switch
        {
            FourierNormalization.None => 1d,
            FourierNormalization.Backward => direction == FourierDirection.Inverse ? reciprocalLength : 1d,
            FourierNormalization.Forward => direction == FourierDirection.Forward ? reciprocalLength : 1d,
            FourierNormalization.Orthonormal => 1d / double.Sqrt((double)length),
            _ => throw new ArgumentOutOfRangeException($"Unsupported FourierNormalization {normalization}."),
        };
    }

    // Ideal composed round-trip factor beta = alpha_first * alpha_second * N for a forward/inverse
    // (or inverse/forward) pair. Derived independently of any production metadata.
    public static double IdealRoundTripFactor(FourierNormalization firstMode, FourierDirection firstDirection, FourierNormalization secondMode, FourierDirection secondDirection, int length)
    {
        double first = IdealScaleFactor(firstMode, firstDirection, length);
        double second = IdealScaleFactor(secondMode, secondDirection, length);
        return first * second * (double)length;
    }

    public static Complex[] ForwardDft(Complex[] input)
    {
        return DirectDft(input, exponentSign: -1);
    }

    public static Complex[] InverseDft(Complex[] input)
    {
        return DirectDft(input, exponentSign: +1);
    }

    public static Complex[] Deterministic(int length, int seed)
    {
        Complex[] input = new Complex[length];
        ulong state = ((ulong)seed * 0x9E3779B97F4A7C15UL) + 0x100000001UL;
        for (int index = 0; index < length; index++)
        {
            state += 0x9E3779B97F4A7C15UL;
            ulong mixed = state;
            mixed = (mixed ^ (mixed >> 30)) * 0xBF58476D1CE4E5B9UL;
            mixed = (mixed ^ (mixed >> 27)) * 0x94D049BB133111EBUL;
            mixed ^= mixed >> 31;
            double real = (2d * ((double)(mixed >> 11) * UnitIntervalScale)) - 1d;

            state += 0x9E3779B97F4A7C15UL;
            mixed = state;
            mixed = (mixed ^ (mixed >> 30)) * 0xBF58476D1CE4E5B9UL;
            mixed = (mixed ^ (mixed >> 27)) * 0x94D049BB133111EBUL;
            mixed ^= mixed >> 31;
            double imaginary = (2d * ((double)(mixed >> 11) * UnitIntervalScale)) - 1d;

            input[index] = new Complex(real, imaginary);
        }

        return input;
    }

    public static Complex[] Constant(int length, double value)
    {
        Complex[] input = new Complex[length];
        for (int index = 0; index < length; index++)
        {
            input[index] = new Complex(value, 0d);
        }

        return input;
    }

    public static Complex[] Impulse(int length, int position)
    {
        Complex[] input = new Complex[length];
        input[position] = new Complex(1d, 0d);
        return input;
    }

    public static Complex[] ComplexExponential(int length, int frequency)
    {
        Complex[] input = new Complex[length];
        for (int index = 0; index < length; index++)
        {
            double angle = 2d * Math.PI * (double)(((long)index * frequency) % length) / (double)length;
            input[index] = new Complex(Math.Cos(angle), Math.Sin(angle));
        }

        return input;
    }

    public static Complex[] RealSinusoid(int length, int frequency)
    {
        Complex[] input = new Complex[length];
        for (int index = 0; index < length; index++)
        {
            double angle = 2d * Math.PI * (double)(((long)index * frequency) % length) / (double)length;
            input[index] = new Complex(Math.Cos(angle), 0d);
        }

        return input;
    }

    public static Complex[] NyquistOscillation(int length)
    {
        Complex[] input = new Complex[length];
        for (int index = 0; index < length; index++)
        {
            input[index] = new Complex(index % 2 == 0 ? 1d : -1d, 0d);
        }

        return input;
    }

    public static Complex[] MultipleComponents(int length, int[] frequency, double[] weight)
    {
        Complex[] input = new Complex[length];
        for (int component = 0; component < frequency.Length; component++)
        {
            double amplitude = weight[component];
            for (int index = 0; index < length; index++)
            {
                double angle = 2d * Math.PI * (double)(((long)index * frequency[component]) % length) / (double)length;
                input[index] += new Complex(amplitude * Math.Cos(angle), amplitude * Math.Sin(angle));
            }
        }

        return input;
    }

    public static Complex[] Scale(Complex[] input, double factor)
    {
        Complex[] output = new Complex[input.Length];
        for (int index = 0; index < input.Length; index++)
        {
            output[index] = new Complex(input[index].Real * factor, input[index].Imaginary * factor);
        }

        return output;
    }

    public static Complex[] FromReal(double[] values)
    {
        Complex[] output = new Complex[values.Length];
        for (int index = 0; index < values.Length; index++)
        {
            output[index] = new Complex(values[index], 0d);
        }

        return output;
    }

    public static Complex[] FromRealAndImaginary(double[] real, double[] imaginary)
    {
        Complex[] output = new Complex[real.Length];
        for (int index = 0; index < real.Length; index++)
        {
            output[index] = new Complex(real[index], imaginary[index]);
        }

        return output;
    }

    public static double SquaredNorm(ImmutableArray<Complex> values)
    {
        double sum = 0d;
        double compensation = 0d;
        foreach (Complex value in values)
        {
            Accumulate(value.Real * value.Real + value.Imaginary * value.Imaginary, ref sum, ref compensation);
        }

        return sum + compensation;
    }

    public static double SquaredNorm(Complex[] values)
    {
        double sum = 0d;
        double compensation = 0d;
        foreach (Complex value in values)
        {
            Accumulate(value.Real * value.Real + value.Imaginary * value.Imaginary, ref sum, ref compensation);
        }

        return sum + compensation;
    }

    // Genuine relative reconstruction error: ||actual - expected||_2 / ||expected||_2.
    // A zero reference norm is handled explicitly: zero difference is 0, nonzero difference is +Infinity.
    public static double RelativeReconstructionError(ImmutableArray<Complex> actual, Complex[] expected)
    {
        if (actual.Length != expected.Length)
        {
            return double.PositiveInfinity;
        }

        double differenceSquared = 0d;
        double differenceCompensation = 0d;
        double referenceSquared = 0d;
        double referenceCompensation = 0d;
        for (int index = 0; index < expected.Length; index++)
        {
            Complex difference = actual[index] - expected[index];
            Accumulate(difference.Real * difference.Real + difference.Imaginary * difference.Imaginary, ref differenceSquared, ref differenceCompensation);
            Complex reference = expected[index];
            Accumulate(reference.Real * reference.Real + reference.Imaginary * reference.Imaginary, ref referenceSquared, ref referenceCompensation);
        }

        double referenceNorm = double.Sqrt(referenceSquared + referenceCompensation);
        double differenceNorm = double.Sqrt(differenceSquared + differenceCompensation);
        if (referenceNorm == 0d)
        {
            return differenceNorm == 0d ? 0d : double.PositiveInfinity;
        }

        return differenceNorm / referenceNorm;
    }

    public static double MaxCoefficientError(ImmutableArray<Complex> actual, Complex[] expected)
    {
        if (actual.Length != expected.Length)
        {
            return double.PositiveInfinity;
        }

        double error = 0d;
        for (int index = 0; index < expected.Length; index++)
        {
            double real = double.Abs(actual[index].Real - expected[index].Real);
            double imaginary = double.Abs(actual[index].Imaginary - expected[index].Imaginary);
            error = double.Max(error, double.Max(real, imaginary));
        }

        return error;
    }

    public static double MaxCoefficientError(ImmutableArray<Complex> actual, ImmutableArray<Complex> expected)
    {
        if (actual.Length != expected.Length)
        {
            return double.PositiveInfinity;
        }

        double error = 0d;
        for (int index = 0; index < expected.Length; index++)
        {
            double real = double.Abs(actual[index].Real - expected[index].Real);
            double imaginary = double.Abs(actual[index].Imaginary - expected[index].Imaginary);
            error = double.Max(error, double.Max(real, imaginary));
        }

        return error;
    }

    public static double MaxConjugateSymmetryError(ImmutableArray<Complex> coefficient)
    {
        int length = coefficient.Length;
        double error = 0d;
        for (int index = 1; index <= (length - 1) / 2; index++)
        {
            Complex left = coefficient[index];
            Complex mirror = coefficient[length - index];
            error = double.Max(error, double.Max(double.Abs(left.Real - mirror.Real), double.Abs(left.Imaginary + mirror.Imaginary)));
        }

        return error;
    }

    public static double MaxSelfPairedImaginary(ImmutableArray<Complex> coefficient)
    {
        double error = double.Abs(coefficient[0].Imaginary);
        int length = coefficient.Length;
        if (length % 2 == 0)
        {
            error = double.Max(error, double.Abs(coefficient[length / 2].Imaginary));
        }

        return error;
    }

    private static Complex[] DirectDft(Complex[] input, int exponentSign)
    {
        int length = input.Length;
        Complex[] output = new Complex[length];
        for (int bin = 0; bin < length; bin++)
        {
            double realSum = 0d;
            double realCompensation = 0d;
            double imaginarySum = 0d;
            double imaginaryCompensation = 0d;
            for (int index = 0; index < length; index++)
            {
                long phase = ((long)bin * index) % length;
                double fraction = (double)phase / (double)length;
                if (fraction > 0.5d)
                {
                    fraction -= 1d;
                }

                double angle = exponentSign * 2d * Math.PI * fraction;
                double cosine = Math.Cos(angle);
                double sine = Math.Sin(angle);
                Accumulate(input[index].Real * cosine, ref realSum, ref realCompensation);
                Accumulate(-input[index].Imaginary * sine, ref realSum, ref realCompensation);
                Accumulate(input[index].Imaginary * cosine, ref imaginarySum, ref imaginaryCompensation);
                Accumulate(input[index].Real * sine, ref imaginarySum, ref imaginaryCompensation);
            }

            output[bin] = new Complex(realSum + realCompensation, imaginarySum + imaginaryCompensation);
        }

        return output;
    }

    private static void Accumulate(double value, ref double sum, ref double compensation)
    {
        double total = sum + value;
        if (double.Abs(sum) >= double.Abs(value))
        {
            compensation += (sum - total) + value;
        }
        else
        {
            compensation += (value - total) + sum;
        }

        sum = total;
    }
}
