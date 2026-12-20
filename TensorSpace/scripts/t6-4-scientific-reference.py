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

Figures printed by this generator are of three kinds and are labelled as such: a
mathematically exact statement (for example the closed-form impulse of an exact chirp,
or an analytically exact zero), an arbitrary-precision numerical evaluation of an exact
quantity at a stated number of significant digits, or a measurement read from another
artefact. The maximum stage count over the admissible lengths is 32, not 31.
The Bluestein sinusoid investigation consumes the binary64 input component bit patterns
exported by the T6.4-R2 numerical diagnostic probe artefact t6-4-r2-bluestein-probe-output.txt
so that it evaluates the identical inputs the production backend saw.
"""

import math
import os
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


def probe_artefact_name():
	"""Committed raw stdout of the T6.4-R2 numerical diagnostic probe, beside this script."""
	return "t6-4-r2-bluestein-probe-output.txt"


def read_probe_export():
	"""Parse the probe artefact: exported binary64 patterns plus the reported measurements.

	The probe prints, per scenario, the internal length, the worst bin, the absolute error, the
	predeclared threshold, the ratio, and the input component bit patterns as fixed-width 16-hex-
	digit chunks in index order (or a single repeated pattern when every component is identical).
	"""
	path = os.path.join(os.path.dirname(os.path.abspath(__file__)), probe_artefact_name())
	scenarios = {}
	key = None
	with open(path, "r", encoding="ascii") as handle:
		for line in handle:
			stripped = line.strip()
			if stripped.startswith("scenario N="):
				if "informational control" in stripped:
					key = None
					continue
				length = int(stripped.split("N=")[1].split(",")[0])
				frequency = int(stripped.split("f=")[1].split(",")[0])
				key = (length, frequency)
				scenarios[key] = {}
				continue
			if key is None:
				continue
			record = scenarios[key]
			if stripped.startswith("backend path"):
				record["internal"] = int(stripped.split("internal m=")[1].split(",")[0])
				record["stages"] = int(stripped.split("stage count L=")[1].strip())
			elif stripped.startswith("worst coefficient index"):
				record["worst"] = int(stripped.split("= ")[1].split(" ")[0])
			elif stripped.startswith("absolute error"):
				record["error"] = float(stripped.split("= ")[1].split(" ")[0])
			elif stripped.startswith("predeclared threshold"):
				record["threshold"] = float(stripped.split("= ")[1].split(" ")[0])
			elif stripped.startswith("error-to-threshold ratio"):
				record["ratio"] = float(stripped.split("= ")[1])
			elif stripped.startswith("input_bit_patterns_real"):
				record["real"] = parse_pattern_stream(stripped.split(": ", 1)[1])
			elif stripped.startswith("input_bit_patterns_imag"):
				record["imag"] = parse_pattern_stream(stripped.split(": ", 1)[1])
			elif stripped.startswith("input_bit_patterns_count"):
				record["checksum"] = int(stripped.split("= ")[-1])
	return scenarios


def parse_pattern_stream(text):
	"""Fixed-width 16-hex-digit chunks in index order, or the stated repeated pattern."""
	text = text.strip()
	if text.startswith("all "):
		repeated = int(text.split("components identical:")[0].split()[-1])
		pattern = text.split("identical: ")[1].split(" (repeated")[0]
		return [pattern] * repeated
	return [text[index:index + 16] for index in range(0, len(text), 16)]


def exact_binary64(pattern):
	"""The exact rational value of the binary64 component with that bit pattern."""
	bits = int(pattern, 16)
	sign = -1 if bits >> 63 else 1
	biased = (bits >> 52) & 0x7FF
	fraction = bits & 0xFFFFFFFFFFFFF
	if biased == 0:
		mantissa = mpmath.mpf(fraction) / mpmath.ldexp(mpmath.mpf(1), 52)
		return mpmath.ldexp(mpmath.mpf(sign) * mantissa, -1022)
	mantissa = 1 + mpmath.mpf(fraction) / mpmath.ldexp(mpmath.mpf(1), 52)
	return mpmath.ldexp(mpmath.mpf(sign) * mantissa, biased - 1023)


def pattern_checksum(patterns):
	"""Wrapping 64-bit sum of the exported patterns, matching the probe's checksum."""
	total = 0
	for pattern in patterns:
		value = int(pattern, 16)
		if value >= (1 << 63):
			value -= 1 << 64
		total += value
	total &= (1 << 64) - 1
	if total >= (1 << 63):
		total -= 1 << 64
	return total


def maximum_stage_count():
	"""The accepted maximum stage count over the admissible lengths is 32, not 31.

	N <= 2^29 (F18), so the padded internal length is m = CeilingToPowerOfTwo(2N - 1) <= 2^30,
	hence ceil(log2(m + 1)) <= 31, and the Bluestein path adds one stage: L(N) <= 32. Equality
	holds at N = 2^29 - 1, where m = 2^30 and L = ceil(log2(2^30 + 1)) + 1 = 31 + 1 = 32.
	"""
	return 32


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
		536870911: 32,  # N = 2^29 - 1, m = 2^30, Bluestein: ceil(log2(2^30 + 1)) + 1 = 32
		536870912: 30,  # N = 2^29, m = 2^29, radix-2: ceil(log2(2^29 + 1)) = 30
	}
	return checks


def sinusoid_investigation(unexpected):
	"""Separate input-generation deviation from backend error for the closed-form sinusoid fixture.

	The fixture builds x[n] = (cos(a), sin(a)) with a = fl(2*pi*fl((n*f) mod N)/N) in binary64, so
	the fixture values are not exact roots of unity. By linearity of the defining DFT sum, the
	spectrum of the actual binary64 input equals the spectrum of the ideal chirp plus DFT(eps) with
	eps[n] = x[n] - exp(i*2*pi*n*f/N). DFT(eps) is the DEVIATION FROM THE IDEAL SPECTRUM; it is not
	the complete spectrum of the rounded input, which is that deviation added to the impulse. The
	ideal chirp spectrum is the mathematically exact impulse (N at bin f, zero elsewhere); the
	printed deviation figures are a 40-digit arbitrary-precision numerical evaluation of that exact
	quantity, and are not exact results.

	The actual binary64 fixture inputs are rebuilt from the component bit patterns exported by the
	T6.4-R2 numerical diagnostic probe, so this reference evaluates the identical inputs the
	production backend saw rather than re-deriving them from its own transcendental library.
	"""
	print("== Bluestein sinusoid investigation (input-generation versus backend error) ==")
	print("fixture: ComplexExponential(N, f) with x[n] = (cos(a), sin(a)), a = fl(2*pi*fl((n*f) mod N)/N)")
	print("target : N at bin f, zero elsewhere (the closed-form impulse of the exact chirp)")
	print("decomposition: spectrum(binary64 input) = ideal impulse spectrum + DFT(eps),")
	print("  eps[n] = x[n] - exp(i*2*pi*n*f/N). DFT(eps) is the deviation from the ideal spectrum,")
	print("  not the complete spectrum of the rounded input.")
	print("input source: the binary64 component bit patterns exported by the T6.4-R2 probe artefact")
	print("  %s (rebuilt exactly here, not re-derived from a transcendental library)." % probe_artefact_name())
	exported = read_probe_export()
	previous_dps = mpmath.mp.dps
	mpmath.mp.dps = 40
	for length, frequency in ((1023, 1022), (4095, 0), (4095, 4094)):
		record = exported.get((length, frequency))
		if record is None:
			unexpected.append(("Probe export missing for N=%d f=%d" % (length, frequency),
							   "a scenario record", "none"))
			continue
		real_patterns = record["real"]
		imag_patterns = record["imag"]
		if len(real_patterns) != length or len(imag_patterns) != length:
			unexpected.append(("Exported pattern count at N=%d f=%d" % (length, frequency),
							  "%d patterns" % length, "%d" % len(real_patterns)))
			continue
		checksum = pattern_checksum(real_patterns + imag_patterns)
		if checksum != record["checksum"]:
			unexpected.append(("Exported bit-stream checksum at N=%d f=%d" % (length, frequency),
							   "%d" % record["checksum"], "%d" % checksum))
			continue
		input_values = [(exact_binary64(real), exact_binary64(imag))
						for real, imag in zip(real_patterns, imag_patterns)]
		print("N=%d, f=%d: %d complex inputs rebuilt from the exported patterns; checksum %d agrees."
			  % (length, frequency, length, checksum))
		if frequency == 0:
			print("  every exported component pattern is 3ff0000000000000 / 0000000000000000, so the")
			print("  fixture is exactly the ideal chirp: eps is identically zero and the input-generation")
			print("  deviation of the closed-form target is exactly zero (a mathematically exact statement).")
			print("  production error (established convention) = %s against threshold %s (ratio %.4f),"
				  % (mpmath.nstr(mpmath.mpf(repr(record["error"])), 8),
					 mpmath.nstr(mpmath.mpf(repr(record["threshold"])), 8), record["ratio"]))
			print("    so the whole observed error is backend error, with zero input-generation deviation.")
		else:
			eps = []
			modulus_deviation = mpmath.mpf(0)
			for index in range(length):
				phase = (index * frequency) % length
				exact_angle = 2 * mpmath.pi * mpmath.mpf(phase) / mpmath.mpf(length)
				ideal_real = mpmath.cos(exact_angle)
				ideal_imag = mpmath.sin(exact_angle)
				actual_real, actual_imag = input_values[index]
				modulus_deviation = max(
					modulus_deviation,
					abs(mpmath.sqrt(actual_real * actual_real + actual_imag * actual_imag) - 1))
				eps.append((actual_real - ideal_real, actual_imag - ideal_imag))
			spectrum = forward_dft_complex(eps)
			magnitudes = [mpmath.sqrt(real * real + imag * imag) for real, imag in spectrum]
			worst = max(range(length), key=lambda index: magnitudes[index])
			deviation = magnitudes[worst]
			print("  max |1 - |x[n]|| = %s (40-digit evaluation of the exact binary64 inputs)"
				  % mpmath.nstr(modulus_deviation, 8))
			print("  deviation from the ideal spectrum max_k |DFT(eps)[k]| = %s at bin %d"
				  % (mpmath.nstr(deviation, 8), worst))
			print("  deviation at the target bin %d = %s"
				  % (frequency, mpmath.nstr(magnitudes[frequency], 8)))
			production_error = record["error"]
			print("  production error (established convention) = %s; the deviation accounts for at most"
				  % mpmath.nstr(mpmath.mpf(repr(production_error)), 8))
			print("    %s of it, so the remainder is attributed to backend error of the Bluestein path"
				  % mpmath.nstr(deviation / mpmath.mpf(repr(production_error)), 3))
			print("    (an attribution from the decomposition, not a proof of a backend bound).")
		internal = record["internal"]
		if internal != length:
			stages = record["stages"]
			internal_stages = internal.bit_length()  # ceil(log2(m + 1)) for a power-of-two m
			model_at_m_stages = C1 * UNIT_EPSILON * internal_stages * internal
			model_at_m_transform_stages = C1 * UNIT_EPSILON * stages * internal
			print("  diagnostic observation only: the model with L(m)=%d and m substituted is %s (ratio %.3f);"
				  % (internal_stages, mpmath.nstr(mpmath.mpf(model_at_m_stages), 6),
					 record["error"] / model_at_m_stages))
			print("    the model with the transform stage count L=%d and m substituted is %s (ratio %.3f)."
				  % (stages, mpmath.nstr(mpmath.mpf(model_at_m_transform_stages), 6),
					 record["error"] / model_at_m_transform_stages))
			print("    Neither figure is a proven bound for the Bluestein chirp convolution; the accepted")
			print("    contract bounds a transform of length N and no bound was widened here.")
		print()
	mpmath.mp.dps = previous_dps
	print("The probe artefact also records, for each scenario, the internal length, stage count, input")
	print("magnitude, worst bin, expected and actual coefficients, error, threshold, ratio and verdict;")
	print("a model overrun there is a reported measurement, not a regression-gate failure.")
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

    print("== maximum stage count over the admissible lengths (allocation-free) ==")
    print("N <= 2^29 (F18), so m = CeilingToPowerOfTwo(2N - 1) <= 2^30, ceil(log2(m + 1)) <= 31,")
    print("and the Bluestein path adds one stage: L(N) <= 32. The previously documented bound of 31")
    print("understated it; equality holds at N = 2^29 - 1, where m = 2^30 and L = 31 + 1 = 32.")
    boundary = (1 << 29) - 1
    boundary_path, boundary_internal = backend_path(boundary)
    boundary_levels = stage_count(boundary)
    print("  N = 2^29 - 1 = %d: path %s, m = %d, L(N) = %d, expected m = 2^30 = %d and L = 32"
          % (boundary, boundary_path, boundary_internal, boundary_levels, 1 << 30))
    if boundary_internal != (1 << 30) or boundary_levels != maximum_stage_count():
        unexpected.append(("Maximum stage count at N = 2^29 - 1",
                           "m = 2^30 and L = 32",
                           "m = %d and L = %d" % (boundary_internal, boundary_levels)))
    print("  this check allocates no transform-sized array; it evaluates the length formulas only.")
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
    print("finiteness of the checked thresholds: C1*u = 2^-47 is exact and L(N) <= 32, so")
    print("(C1*u)*L <= 2^-47 * 32 = 2^-42 is exact; with |alpha|*N <= 2^29*(1+u) the leading factor")
    print("is at most 2^-42 * 2^29 * (1+u) < 1, so the per-element threshold cannot overflow for finite M.")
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
