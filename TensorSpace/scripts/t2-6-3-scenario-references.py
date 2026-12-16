"""T2.6.3 independent scientific reference generator (scenarios A, C and E).

Fixture A (also used by the scenario C goodness-of-fit comparison):
    N = 64, includeLinearTrend = false, frequencies {1/16, 1/32}, p = 5,
    centred coordinates t = j - (N - 1)/2 = j - 31.5, observations
        y_j = 0.75 + 2.5*cos(2*pi*(1/16)*t + 0.4) + 1.25*cos(2*pi*(1/32)*t - 0.9).

Because 64 is an exact multiple of both period lengths (16 and 32), every pair
of distinct design columns is exactly orthogonal: the trigonometric addition
theorems reduce each pair to a sum of exp(2*pi*i*k*t) over whole periods for a
nonzero integer k, and such a sum vanishes.  The column norms are 8 and 4*sqrt(2)
up to the same exactness, so the production column-normalized design has five
orthonormal columns and the analytic closed-form reference is

    sigma_1 = ... = sigma_5 = 1,  kappa = 1, rank = p = 5, sum(sigma_i^2) = p.

The script confirms that claim at 60 significant digits through two independent
routes (one-sided Jacobi orthogonalization of the normalized design, and the
Gram eigensolver, admissible here because kappa^2 = 1 <= 2^40).

The fixture goodness-of-fit reference is EXACT, not high-precision.  The fixture
observations are a sum of phase-shifted cosines, and the trigonometric addition
theorems put them exactly in the span of the design, so the mathematical least-squares
residual is exactly zero.  Hence the scenario A/C reference is

    mean = 3/4,  SST = 64*(2.5^2 + 1.25^2)/2 = 250,  SSE = 0,  R-squared = 1,
    MAE = 0,  population residual RMS = 0,  largest residual = 0  (all exact),

and the scenario E transformed series carries the same exact SSE = 0 and exact
R-squared = 1, because a trailing window maps a tone at frequency f to a tone at the
same frequency.  Any NONZERO value an arbitrary-precision evaluation produces for those
quantities is an artefact of the working precision, never a reference value: the script
reports such artefacts separately and proves the fact by re-evaluating at a higher
precision, which shrinks them.  Math.NET, and therefore the production solver, is never
used as a reference.

Reproduce with:  python t2-6-3-scenario-references.py
"""

import mpmath as mp

mp.mp.dps = 60

N = 64
FREQ = [mp.mpf(1) / 16, mp.mpf(1) / 32]
OFFSET = mp.mpf("0.75")
FIRST = (mp.mpf("2.5"), mp.mpf("0.4"))
SECOND = (mp.mpf("1.25"), -mp.mpf("0.9"))


def dot(a, b):
    return sum(x * y for x, y in zip(a, b))


def design(count, frequencies):
    """Raw design columns in the production order and production centring."""
    center = (mp.mpf(count) - 1) / 2
    columns = [[mp.mpf(1) for _ in range(count)]]
    for frequency in frequencies:
        cosine = []
        sine = []
        for j in range(count):
            angle = (2 * mp.pi * frequency) * (mp.mpf(j) - center)
            cosine.append(mp.cos(angle))
            sine.append(mp.sin(angle))
        columns.append(cosine)
        columns.append(sine)
    return columns


def normalized(count, frequencies):
    """Column normalization exactly as the accepted fitter performs it."""
    return [[entry / mp.sqrt(dot(column, column)) for entry in column]
            for column in design(count, frequencies)]


def jacobi(matrix):
    """One-sided Jacobi: the final column norms are the singular values."""
    work = [list(column) for column in matrix]
    pairs = [(a, b) for a in range(len(work)) for b in range(a + 1, len(work))]
    tolerance = mp.mpf("1e-55")
    sweeps = 0
    rotations = 0
    off_diagonal = mp.mpf(0)
    while True:
        sweeps += 1
        for a, b in pairs:
            alpha = dot(work[a], work[a])
            beta = dot(work[b], work[b])
            gamma = dot(work[a], work[b])
            if abs(gamma) <= tolerance * mp.sqrt(alpha * beta):
                continue
            # Stable half-angle form (F83): atan2 keeps phi defined when gamma == beta.
            phi = mp.atan2(2 * gamma, alpha - beta) / 2
            cosine, sine = mp.cos(phi), mp.sin(phi)
            first, second = list(work[a]), list(work[b])
            for index in range(len(first)):
                work[a][index] = cosine * first[index] + sine * second[index]
                work[b][index] = -sine * first[index] + cosine * second[index]
            rotations += 1
        off_diagonal = max((abs(dot(work[a], work[b])) for a, b in pairs), default=mp.mpf(0))
        if off_diagonal <= tolerance:
            break
        if sweeps >= 200:
            raise SystemExit("Jacobi orthogonalization did not converge inside the sweep limit")
    return sorted(mp.sqrt(dot(column, column)) for column in work), sweeps, rotations, off_diagonal


def gram(matrix):
    """Independent Gram eigensolver route (admissible only for well conditioned designs)."""
    gram_matrix = [[dot(row_a, row_b) for row_b in matrix] for row_a in matrix]
    eigenvalues = mp.eigsy(mp.matrix(gram_matrix))[0]
    return sorted(mp.sqrt(max(value, mp.mpf(0))) for value in eigenvalues), gram_matrix


def report(label, count, frequencies, unit_reference):
    """Design diagnostics.

    unit_reference is true only where the design is provably orthonormal, which is the
    only place an analytic unit singular-value reference exists.
    """
    matrix = normalized(count, frequencies)
    p = len(matrix)
    products = [dot(matrix[a], matrix[b]) for a in range(p) for b in range(a + 1, p)]
    norms = [mp.sqrt(dot(column, column)) for column in matrix]
    print(f"--- {label}: N = {count}, frequencies = {[str(f) for f in frequencies]}, p = {p}")
    print("largest normalized-design off-diagonal inner product: "
          f"{mp.nstr(max(abs(v) for v in products), 20)}")
    print("normalized-design column-norm deviation from 1 (a check of the normalization "
          "routine, not of orthogonality): "
          f"{mp.nstr(max(abs(v - 1) for v in norms), 20)}")
    gram_values, gram_matrix = gram(matrix)
    jacobi_values, sweeps, rotations, residual = jacobi(matrix)
    if unit_reference:
        print("analytic closed-form singular values: " + str([mp.mpf(1)] * p))
    else:
        print("analytic closed-form singular values: none (the design is not orthogonal, "
              "so no unit singular-value reference applies)")
    print(f"Gram eigensolver singular values: {[mp.nstr(v, 40) for v in gram_values]}")
    print(f"one-sided Jacobi singular values: {[mp.nstr(v, 40) for v in jacobi_values]}")
    print(f"Jacobi convergence: {sweeps} sweeps, {rotations} rotations, "
          f"residual {mp.nstr(residual, 10)}")
    print("cross-route disagreement (Gram vs Jacobi): "
          f"{mp.nstr(max(abs(a - b) for a, b in zip(gram_values, jacobi_values)), 10)}")
    if unit_reference:
        print("largest deviation of a Jacobi singular value from the analytic value 1: "
              f"{mp.nstr(max(abs(v - 1) for v in jacobi_values), 10)}")
    print("trace identity sum(sigma_i^2) = "
          f"{mp.nstr(sum(gram_matrix[k][k] for k in range(p)), 30)} (must equal p = {p})")
    print(f"condition number reference: {mp.nstr(jacobi_values[-1] / jacobi_values[0], 30)}")
    print()
    return matrix


first_design = report("scenario A design", N, FREQ, True)

observations = []
for j in range(N):
    t = mp.mpf(j) - (mp.mpf(N) - 1) / 2
    observations.append(OFFSET
        + FIRST[0] * mp.cos((2 * mp.pi * FREQ[0]) * t + FIRST[1])
        + SECOND[0] * mp.cos((2 * mp.pi * FREQ[1]) * t + SECOND[1]))

print("--- scenario A/C fixture goodness-of-fit (mathematical reference, exact)")
print("mean = 3/4 = 0.75 exactly (the cosine sums over whole periods vanish)")
print("SST = 64*(2.5^2 + 1.25^2)/2 = 250 exactly (the cross term is a sum over a full")
print("      period of frequencies 1/32 and 3/32 and therefore also vanishes)")
print("SSE = 0, R-squared = 1, MAE = 0, population residual RMS = 0, largest residual = 0")
print("      exactly: the addition theorems write every observation as an exact linear")
print("      combination of the five design columns, so the mathematical fit reproduces")
print("      the fixture and the residual is identically zero.")
print(f"60-digit evaluation of the same fixture: mean = {mp.nstr(sum(observations) / N, 30)},"
      f" SST = {mp.nstr(sum((value - OFFSET) ** 2 for value in observations), 30)}")
print()


def residual_artefact(count, frequencies, window, working_digits):
    """Least-squares residual of the fixture at a given working precision.

    The solve goes through the Gram system, so it does not lean on the orthonormal
    shortcut; the returned magnitudes are evaluation artefacts, not references.
    """
    previous = mp.mp.dps
    mp.mp.dps = working_digits
    center = (mp.mpf(count) - 1) / 2
    values = [OFFSET
        + FIRST[0] * mp.cos((2 * mp.pi * frequencies[0]) * (mp.mpf(j) - center) + FIRST[1])
        + SECOND[0] * mp.cos((2 * mp.pi * frequencies[1]) * (mp.mpf(j) - center) + SECOND[1])
        for j in range(count)]
    if window > 1:
        values = [sum(values[k:k + window]) / window for k in range(count - window + 1)]
    matrix = normalized(len(values), frequencies)
    gram_matrix = [[dot(column_a, column_b) for column_b in matrix] for column_a in matrix]
    right = [dot(values, column) for column in matrix]
    solution = mp.lu_solve(mp.matrix(gram_matrix), mp.matrix(right))
    fitted = [sum(solution[k, 0] * matrix[k][j] for k in range(len(matrix)))
              for j in range(len(values))]
    residuals = [values[j] - fitted[j] for j in range(len(values))]
    mp.mp.dps = previous
    return sum(value * value for value in residuals), max(abs(value) for value in residuals)


for digits in (60, 90):
    sse, largest = residual_artefact(N, FREQ, 1, digits)
    print(f"evaluation artefact at {digits} digits (scenario A/C, mathematical value 0): "
          f"SSE = {mp.nstr(sse, 12)}, largest residual = {mp.nstr(largest, 12)}")
print("The artefact shrinks by about 10^60 when the working precision grows by 30 digits,")
print("which establishes that it is an evaluation error and not a mathematical quantity.")
print()

WINDOW = 3
transformed = [sum(observations[k:k + WINDOW]) / WINDOW for k in range(N - WINDOW + 1)]
count = len(transformed)
report("scenario E design", count, FREQ, False)
transformed_design = normalized(count, FREQ)
transformed_mean = sum(transformed) / count
transformed_sst = sum((value - transformed_mean) ** 2 for value in transformed)

print("--- scenario E transformed series (trailing window 3, exact real mean)")
print(f"transformed sample count = {count} (N - window + 1)")
print(f"transformed mean (60-digit evaluation of an exact real) = {mp.nstr(transformed_mean, 30)}")
print(f"transformed SST (60-digit evaluation of an exact real) = {mp.nstr(transformed_sst, 30)}")
print("transformed SSE = 0, R-squared = 1, MAE = 0 and population residual RMS = 0 exactly:")
print("a trailing window of unit-spaced samples maps cos(2*pi*f*t + phi) onto a scalar")
print("multiple of cos(2*pi*f*t + psi) at the same frequency, so the windowed series is")
print("again an exact linear combination of the design columns.")
for digits in (60, 90):
    sse, largest = residual_artefact(count, FREQ, WINDOW, digits)
    print(f"evaluation artefact at {digits} digits (scenario E, mathematical value 0): "
          f"SSE = {mp.nstr(sse, 12)}, largest residual = {mp.nstr(largest, 12)}")
transformed_products = [abs(dot(transformed_design[a], transformed_design[b]))
                        for a in range(len(transformed_design))
                        for b in range(a + 1, len(transformed_design))]
print("transformed design largest off-diagonal inner product = "
      f"{mp.nstr(max(transformed_products), 20)}")
print()

print("Exactness notes:")
print("- the printed off-diagonal inner products for the scenario A design are rounding")
print("  artefacts of sums that vanish exactly: 64 is a multiple of 16 and of 32, so")
print("  every full period of exp(2*pi*i*k*t) cancels and the addition theorems reduce")
print("  each distinct column pair to such a sum for a nonzero integer k.")
print("- the analytic unit singular-value reference is printed ONLY for the scenario A")
print("  design. The scenario E design (N = 62 is not a multiple of 16 or 32) is not")
print("  orthogonal, so its singular values come from the two independent numeric routes")
print("  alone and carry no unit reference.")
print("- a trailing window maps a tone at frequency f to a tone at the same frequency")
print("  (a geometric sum of the window's unit vectors rescales the amplitude and shifts")
print("  the phase), so the windowed series stays inside the fitted span and its exact")
print("  R-squared is exactly one. The window does change the design column inner")
print("  products, so the transformed design is not orthogonal and the unit singular-value")
print("  reference does not transfer to it.")
print("- design entries are not exactly representable in binary64, so production singular")
print("  values are not bitwise 1 and production residuals are not bitwise zero; the")
print("  predeclared absolute tolerance 2^-44 * sigma_max (T2.6-NUMERICAL-SPEC.md section")
print("  5, general rule for N <= 128) is the comparison used by the scenario A fixture,")
print("  and the exact-rational references over the PUBLISHED binary64 vectors are the")
print("  bitwise comparisons used by the scenario C goodness-of-fit fixture.")
