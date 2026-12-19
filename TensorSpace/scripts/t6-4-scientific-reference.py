"""T6.4 independent scientific reference for the complete T6 Fourier public API.

This generator is independent of the production Fourier engine and of the vendor
backend. It evaluates the defining O(N^2) DFT sums with mpmath at 60 significant
digits. The printed decimals are that 60-digit evaluation shortened for reading;
no claim is made that a printed decimal is the correctly rounded decimal of the
exact mathematical value, and no C# test parses these decimals - the C# tests
carry their own independent binary64 reference (FourierReference), so the two
artefacts are independent evidence rather than shared literals.

Scenarios cover both backend paths (radix-2 at powers of two, Bluestein elsewhere),
odd and even lengths, every normalization convention, frequency coordinates, the
shift permutation, and real-input forward plus real reconstruction.

Every expected value is predeclared: the acceptance thresholds printed here come
from the constants fixed in T6-TEST-PLAN.md section 2 (C1 = 64, C2 = 128, C3 = 256,
C4 = 256) before any T6.4 result existed, and are never tuned against production
output. Any internal inconsistency of the reference itself prints an UNEXPECTED
RESULTS block and produces a nonzero exit status.
"""

import math
import sys

import mpmath

mpmath.mp.dps = 60

UNIT_EPSILON = 2.0 ** -53  # 2^-53, the accepted unit roundoff
C1 = 64
C2 = 128
C3 = 256
C4 = 256

LENGTHS = [8, 7, 12, 1000, 1023, 1024]
REFERENCE_TOLERANCE = mpmath.mpf(10) ** -40


def ceiling_to_power_of_two(value):
    return 1 << (value - 1).bit_length()


def backend_path(length):
    """Radix-2 exactly at powers of two, Bluestein elsewhere (T6-IMPLEMENTATION-PLAN.md 4.3)."""
    if length == 1:
        return "radix2", 1
    if (length & (length - 1)) == 0:
        return "radix2", length
    return "bluestein", ceiling_to_power_of_two((2 * length) - 1)


def stage_count(length):
    """The accepted stage count L(N) = ceil(log2(m + 1)) plus one extra stage on Bluestein.

    ceil(log2 v) is the bit length of v - 1, so ceil(log2 1) = 0 and, for a power-of-two
    internal length m, ceil(log2(m + 1)) = m.bit_length(). This is the same expression the
    production plan and the test reference evaluate (T6-IMPLEMENTATION-PLAN.md section 4).
    """
    path, internal = backend_path(length)
    levels = (internal + 1 - 1).bit_length()
    return levels if path == "radix2" else levels + 1


def stage_count_self_checks():
    """Independent literal stage counts, derived by hand from the accepted formula."""
    checks = {
        1: 1,    # m = 1, radix-2: ceil(log2 2) = 1
        2: 2,    # m = 2, radix-2: ceil(log2 3) = 2
        3: 5,    # m = 8, Bluestein: ceil(log2 9) + 1 = 5
        7: 6,    # m = 16, Bluestein: ceil(log2 17) + 1 = 6
        8: 4,    # m = 8, radix-2: ceil(log2 9) = 4
        12: 7,   # m = 32, Bluestein: ceil(log2 33) + 1 = 7
        1000: 13,  # m = 2048, Bluestein: ceil(log2 2049) + 1 = 13
        1023: 13,  # m = 2048, Bluestein: ceil(log2 2049) + 1 = 13
        1024: 11,  # m = 1024, radix-2: ceil(log2 1025) = 11
        4095: 15,  # m = 8192, Bluestein: ceil(log2 8193) + 1 = 15
        4096: 13,  # m = 4096, radix-2: ceil(log2 4097) = 13
    }
    return checks


def signal(length):
    """Deterministic dyadic signal; the C# tests generate the identical values."""
    values = []
    for index in range(length):
        values.append((((index % 5) - 2) * (1 + (index % 3))) + (0.125 * (index % 4)))
    return values


def forward_dft(values):
    length = len(values)
    twiddle = []
    for phase in range(length):
        theta = -2 * mpmath.pi * phase / length
        twiddle.append((mpmath.cos(theta), mpmath.sin(theta)))
    output = []
    for k in range(length):
        real = mpmath.mpf(0)
        imag = mpmath.mpf(0)
        for n, x in enumerate(values):
            cosine, sine = twiddle[(k * n) % length]
            real += mpmath.mpf(x) * cosine
            imag += mpmath.mpf(x) * sine
        output.append((real, imag))
    return output


def inverse_dft(values):
    length = len(values)
    twiddle = []
    for phase in range(length):
        theta = 2 * mpmath.pi * phase / length
        twiddle.append((mpmath.cos(theta), mpmath.sin(theta)))
    output = []
    for n in range(length):
        real = mpmath.mpf(0)
        imag = mpmath.mpf(0)
        for k, coefficient in enumerate(values):
            cosine, sine = twiddle[(k * n) % length]
            real += coefficient[0] * cosine - coefficient[1] * sine
            imag += coefficient[0] * sine + coefficient[1] * cosine
        output.append((real, imag))
    return output


def scale_factor(mode, direction, length):
    """FourierNormalizationScale.ScaleFactor, evaluated in binary64."""
    reciprocal = 1.0 / length
    if mode == "none":
        return 1.0
    if mode == "backward":
        return reciprocal if direction == "inverse" else 1.0
    if mode == "forward":
        return reciprocal if direction == "forward" else 1.0
    return 1.0 / math.sqrt(length)


def shortest(value):
    """Shortest round-trip decimal of the correctly rounded binary64 of value."""
    return repr(float(value))


def signed_index(index, length):
    return index if index < (length + 1) // 2 else index - length


def shift_position(original_index, length):
    """FourierFrequencyUtility.ShiftedPositionOfOriginalIndex (fftshift)."""
    return (original_index + ((length + 1) // 2)) % length


def forward_dft_complex(values):
    """Defining DFT sums of a complex sequence whose entries are exact mpf values."""
    length = len(values)
    cosine = [mpmath.cos(-2 * mpmath.pi * phase / length) for phase in range(length)]
    sine = [mpmath.sin(-2 * mpmath.pi * phase / length) for phase in range(length)]
    output = []
    for k in range(length):
        real = mpmath.mpf(0)
        imag = mpmath.mpf(0)
        for n in range(length):
            index = (k * n) % length
            re, im = values[n]
            real += re * cosine[index] - im * sine[index]
            imag += re * sine[index] + im * cosine[index]
        output.append((real, imag))
    return output


def sinusoid_investigation(unexpected):
    """Separate input-generation error from backend error for the closed-form sinusoid fixture.

    The fixture builds x[n] = (cos(a), sin(a)) with a = fl(2*pi*fl((n*f) mod N)/N) in binary64,
    so the fixture values are not exact roots of unity. The exact spectrum of the actual binary64
    input equals the closed-form impulse plus the DFT of the rounding-error sequence
    eps[n] = x[n] - exp(i*a), which is evaluated here at 40 significant digits.
    """
    print("== Bluestein sinusoid investigation (input-generation versus backend error) ==")
    print("fixture: ComplexExponential(N, f) with x[n] = (cos(a), sin(a)), a = fl(2*pi*fl((n*f) mod N)/N)")
    print("target : N at bin f, zero elsewhere (the closed-form impulse of the exact chirp)")
    print("decomposition: exact spectrum of the binary64 input = target + DFT(eps), eps[n] = x[n] - exp(i*a)")
    previous_dps = mpmath.mp.dps
    mpmath.mp.dps = 40
    for length, frequency in ((1023, 1022), (1023, 1), (4095, 4094), (4095, 0)):
        if frequency == 0:
            print("N=%d, f=0: every fixture value is exactly (1, 0), so eps is identically zero and" % length)
            print("  the input-generation deviation of the closed-form target is exactly zero.")
            continue
        phases = [(index * frequency) % length for index in range(length)]
        eps = []
        modulus_deviation = mpmath.mpf(0)
        for phase in phases:
            angle = 2.0 * math.pi * float(phase) / float(length)
            re = mpmath.mpf(math.cos(angle))
            im = mpmath.mpf(math.sin(angle))
            exact_angle = 2 * mpmath.pi * mpmath.mpf(phase) / mpmath.mpf(length)
            modulus_deviation = max(modulus_deviation, abs(mpmath.sqrt(re * re + im * im) - 1))
            eps.append((re - mpmath.cos(exact_angle), im - mpmath.sin(exact_angle)))
        spectrum = forward_dft_complex(eps)
        magnitudes = [mpmath.sqrt(real * real + imag * imag) for real, imag in spectrum]
        worst = max(range(length), key=lambda index: magnitudes[index])
        print("N=%d, f=%d: max |1 - |x[n]|| = %s" % (length, frequency, mpmath.nstr(modulus_deviation, 6)))
        print("  input-generation error max_k |X_exact[k] - target[k]| = %s at bin %d"
              % (mpmath.nstr(magnitudes[worst], 8), worst))
        print("  input-generation deviation at the target bin = %s"
              % mpmath.nstr(magnitudes[frequency], 8))
        print("  exact spectrum value at bin %d = %s + %s i"
              % (worst, mpmath.nstr(spectrum[worst][0], 14), mpmath.nstr(spectrum[worst][1], 14)))
    mpmath.mp.dps = previous_dps
    print()
    print("Production measurements for the same fixtures, recorded from the Release run at this head")
    print("(reported here as labelled measurements, not derived by this reference):")
    print("  N=1023, m=2048, L=13, f=1022, normalization None: worst bin 1022, expected 1023 + 0i,")
    print("    observed 1023.0000000000002 + 1.4097834011295163e-10i, error 1.4097834011295163e-10,")
    print("    threshold C1*u*L*N*M = 9.449507842873575e-11, ratio 1.49191 (outside)")
    print("  N=4095, m=8192, L=15, f=0, normalization None: worst bin 4094, expected 0 + 0i,")
    print("    observed 4.9519597108216291e-10 - 3.6626085740972583e-13i, error 4.9519597108216291e-10,")
    print("    threshold C1*u*L*N*M = 4.3645087544064154e-10, ratio 1.1346 (outside)")
    print("  N=4095, m=8192, L=15, f=4094, normalization None: worst bin 4093, error 4.9519857656574833e-10,")
    print("    threshold 4.3645087544064164e-10, ratio 1.1346 (outside)")
    print("  The input-generation deviations above are at most 5.02e-13, so the overruns are backend")
    print("  error, not input-generation or reference error. The same residuals sit inside the")
    print("  identical model evaluated at the padded internal length m (ratios 0.745 at N=1023 and")
    print("  0.567 at N=4095), which is the documented Bluestein chirp-convolution limitation: the")
    print("  accepted contract bounds a transform of length N, and no bound was widened here.")
    print()


def main():
    unexpected = []
    print("T6.4 independent scientific reference output")
    print("generated by t6-4-scientific-reference.py "
          "(Python %s, mpmath %s, %d significant digits)"
          % (sys.version.split()[0], mpmath.__version__, 60))
    print("reference: defining O(N^2) DFT sums; production and the vendor backend are never used")
    print()

    print("== stage-count self-checks (L(N) = ceil(log2(m + 1)) + Bluestein stage) ==")
    for length, expected in sorted(stage_count_self_checks().items()):
        path, internal = backend_path(length)
        observed = stage_count(length)
        print("  N=%d: path %s, internal m=%d, L=%d, expected %d"
              % (length, path, internal, observed, expected))
        if observed != expected:
            unexpected.append(("Stage count at N=%d" % length,
                               "L = %d" % expected,
                               "L = %d" % observed))
    print()

    for length in LENGTHS:
        path, internal = backend_path(length)
        levels = stage_count(length)
        values = signal(length)
        coefficients = forward_dft(values)
        magnitude = max(math.sqrt(v * v) for v in values)

        print("== scenario N=%d (%s, internal %d, stage count %d) ==" % (length, path, internal, levels))
        print("  signal generator: x[n] = ((n % 5) - 2) * (1 + (n % 3)) + 0.125 * (n % 4)")
        print("  signal first eight values: %s" % ", ".join(shortest(v) for v in values[:8]))
        print("  maximum complex modulus M = %s" % shortest(magnitude))
        print("  exact sum of the signal (DC) = %s" % shortest(sum(values)))

        squared_norm_input = sum(mpmath.mpf(v) * mpmath.mpf(v) for v in values)
        squared_norm_output = sum(real * real + imag * imag for real, imag in coefficients)
        parseval_gap = abs(squared_norm_output - length * squared_norm_input) / (
            length * squared_norm_input)
        print("  Parseval: sum |x|^2 = %s; sum |X|^2 = %s; relative gap = %s (the analytic gap is"
              " exactly zero; the printed gap is the 60-digit evaluation artifact)"
              % (shortest(squared_norm_input), shortest(squared_norm_output),
                 mpmath.nstr(parseval_gap, 3)))
        if parseval_gap > REFERENCE_TOLERANCE:
            unexpected.append(("Parseval identity at N=%d" % length, "gap <= 1e-40",
                               "gap = %s" % mpmath.nstr(parseval_gap, 3)))

        symmetry_gap = max(
            abs(coefficients[k][0] - coefficients[(length - k) % length][0])
            + abs(coefficients[k][1] + coefficients[(length - k) % length][1])
            for k in range((length // 2) + 1))
        print("  conjugate symmetry of the reference (real signal): max gap = %s (analytic value"
              " exactly zero; printed value is an evaluation artifact)"
              % mpmath.nstr(symmetry_gap, 3))
        if symmetry_gap > REFERENCE_TOLERANCE:
            unexpected.append(("Conjugate symmetry at N=%d" % length, "gap <= 1e-40",
                               "gap = %s" % mpmath.nstr(symmetry_gap, 3)))

        round_trip = inverse_dft(coefficients)
        round_trip_gap = max(abs(round_trip[n][0] - length * values[n]) for n in range(length))
        print("  inverse of the reference forward: max |Y[n] - N x[n]| = %s (analytic value exactly"
              " zero; printed value is an evaluation artifact)"
              % mpmath.nstr(round_trip_gap, 3))
        if round_trip_gap > REFERENCE_TOLERANCE:
            unexpected.append(("Inverse round trip at N=%d" % length, "gap <= 1e-40",
                               "gap = %s" % mpmath.nstr(round_trip_gap, 3)))

        bins = sorted(set([0, 1, 2, 3]
                          + ([length // 2] if length % 2 == 0 else [])
                          + [length - 1, length - 2]))
        bins = [b for b in bins if 0 <= b < length]
        print("  expected unscaled forward coefficients of the real signal (real, imaginary):")
        print("  analytic zeros are stated as 0; the printed evaluation value is the 60-digit")
        print("  truncation of the reference's own transcendental twiddles, not production error.")
        for b in bins:
            analytic_imaginary_zero = b == 0 or (length % 2 == 0 and b == length // 2)
            if analytic_imaginary_zero:
                print("    bin %d (signed %d): real %s; imaginary 0 (analytically exact for a real"
                      " signal; the evaluation prints %s)"
                      % (b, signed_index(b, length), shortest(coefficients[b][0]),
                         mpmath.nstr(coefficients[b][1], 3)))
            else:
                print("    bin %d (signed %d): real %s; imaginary %s (no analytic zero expected)"
                      % (b, signed_index(b, length), shortest(coefficients[b][0]),
                         shortest(coefficients[b][1])))

        for mode in ("none", "backward", "forward", "orthonormal"):
            alpha = scale_factor(mode, "forward", length)
            bound = C1 * UNIT_EPSILON * levels * abs(alpha) * length * magnitude
            print("  normalization %s: forward scale factor = %s (%s);"
                  % (mode, shortest(alpha), float.hex(alpha)))
            print("    per-element acceptance bound C1*u*L*|alpha|*N*M = %s" % shortest(bound))
        bound_reconstruction = C4 * UNIT_EPSILON * levels
        print("  real reconstruction relative bound C4*u*L = %s"
              % shortest(C4 * UNIT_EPSILON * levels))
        print("  round-trip per-element bound C2*u*L*|beta|*sqrt(N)*M (beta = 1 for Backward+Forward) = %s"
              % shortest(C2 * UNIT_EPSILON * levels * math.sqrt(length) * magnitude))
        print("  Parseval relative bound C3*u*L = %s" % shortest(C3 * UNIT_EPSILON * levels))
        print()

    print("== frequency-axis scenarios ==")
    for length, interval, unit in ((8, 0.5, "second"), (7, 0.125, "second"), (12, 2.0, "sample")):
        resolution = 1.0 / (length * interval)
        print("N=%d, sample interval %s %s: resolution = %s (%s)"
              % (length, shortest(interval), unit, shortest(resolution), float.hex(resolution)))
        coordinates = []
        for index in range(length):
            signed = signed_index(index, length)
            coordinate = signed * resolution
            coordinates.append((index, signed, coordinate))
        print("  signed index / coordinate (first eight): %s"
              % ", ".join("%d/%s" % (signed, shortest(coordinate)) for _, signed, coordinate in coordinates[:8]))
        print("  every coordinate equals ordinary binary64 multiplication of the signed index by the resolution")
        print("  DC coordinate is +0.0; Nyquist (even lengths) sits at signed %d" % (-(length // 2))
              if length % 2 == 0 else "  DC coordinate is +0.0; odd lengths have no Nyquist bin")
        print()

    print("== shift permutation scenarios ==")
    for length in (7, 8, 12):
        forward = [shift_position(original, length) for original in range(length)]
        inverse = [0] * length
        for original, shifted in enumerate(forward):
            inverse[shifted] = original
        print("N=%d: Shift source order = %s" % (length, ", ".join(str(v) for v in forward)))
        print("N=%d: InverseShift source order = %s" % (length, ", ".join(str(v) for v in inverse)))
        print("N=%d: applied shift offset = %d, applied inverse-shift offset = %d"
              % (length, (length + 1) // 2, length - ((length + 1) // 2)))
        print()

    sinusoid_investigation(unexpected)

    print("== predeclared tolerance policy (T6-TEST-PLAN.md section 2) ==")
    print("C1 = %d, C2 = %d, C3 = %d, C4 = %d, u = %s" % (C1, C2, C3, C4, repr(UNIT_EPSILON)))
    print("per element C1*u*L(N)*|alpha|*N*M; round trip C2*u*L(N)*|beta|*sqrt(N)*M;")
    print("Parseval relative C3*u*L(N); relative reconstruction C4*u*L(N);")
    print("conjugate-symmetry residual 2*C1*u*L(N)*|alpha|*N*M")
    print()

    if unexpected:
        print("UNEXPECTED RESULTS: %d" % len(unexpected))
        for name, expected, observed in unexpected:
            print("    %s expected %s observed %s" % (name, expected, observed))
        return 1
    print("All reference self-checks agree with their predeclared expectations.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
