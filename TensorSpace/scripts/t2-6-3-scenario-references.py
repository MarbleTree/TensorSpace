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
Gram eigensolver, admissible here because kappa^2 = 1 <= 2^40) and reports the
goodness-of-fit quantities of the same fixture as high-precision reals.  Math.NET,
and therefore the production solver, is never used as a reference.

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


def report(label, count, frequencies):
    matrix = normalized(count, frequencies)
    p = len(matrix)
    products = [dot(matrix[a], matrix[b]) for a in range(p) for b in range(a + 1, p)]
    norms = [mp.sqrt(dot(column, column)) for column in matrix]
    print(f"--- {label}: N = {count}, frequencies = {[str(f) for f in frequencies]}, p = {p}")
    print("largest normalized-design off-diagonal inner product: "
          f"{mp.nstr(max(abs(v) for v in products), 20)}")
    print("largest normalized-design column-norm deviation from 1: "
          f"{mp.nstr(max(abs(v - 1) for v in norms), 20)}")
    gram_values, gram_matrix = gram(matrix)
    jacobi_values, sweeps, rotations, residual = jacobi(matrix)
    print("analytic closed-form singular values: " + str([mp.mpf(1)] * p))
    print(f"Gram eigensolver singular values: {[mp.nstr(v, 40) for v in gram_values]}")
    print(f"one-sided Jacobi singular values: {[mp.nstr(v, 40) for v in jacobi_values]}")
    print(f"Jacobi convergence: {sweeps} sweeps, {rotations} rotations, "
          f"residual {mp.nstr(residual, 10)}")
    print("cross-route disagreement (Gram vs Jacobi): "
          f"{mp.nstr(max(abs(a - b) for a, b in zip(gram_values, jacobi_values)), 10)}")
    print("largest deviation of a Jacobi singular value from the analytic value 1: "
          f"{mp.nstr(max(abs(v - 1) for v in jacobi_values), 10)}")
    print(f"trace identity sum(sigma_i^2) = {mp.nstr(sum(gram_matrix[k][k] for k in range(p)), 30)}"
          f" (must equal p = {p})")
    print(f"condition number reference: {mp.nstr(jacobi_values[-1] / jacobi_values[0], 30)}")
    print()
    return matrix


first_design = report("scenario A design", N, FREQ)

observations = []
for j in range(N):
    t = mp.mpf(j) - (mp.mpf(N) - 1) / 2
    observations.append(OFFSET
        + FIRST[0] * mp.cos((2 * mp.pi * FREQ[0]) * t + FIRST[1])
        + SECOND[0] * mp.cos((2 * mp.pi * FREQ[1]) * t + SECOND[1]))

mean = sum(observations) / N
sst = sum((value - mean) ** 2 for value in observations)
projections = [dot(observations, column) for column in first_design]
fitted = [sum(projections[k] * first_design[k][j] for k in range(len(first_design)))
          for j in range(N)]
residuals = [observations[j] - fitted[j] for j in range(N)]
sse = sum(value * value for value in residuals)
p = len(first_design)

print("--- scenario A/C fixture goodness-of-fit (mathematical reference, 60 digits)")
print(f"mean = {mp.nstr(mean, 30)}")
print(f"SST = {mp.nstr(sst, 30)}")
print(f"SSE = {mp.nstr(sse, 30)}")
print(f"R-squared = {mp.nstr(1 - sse / sst, 30)}")
print(f"MAE = {mp.nstr(sum(abs(v) for v in residuals) / N, 30)}")
print(f"population RMS of residuals (the published residual RMS) = {mp.nstr(mp.sqrt(sse / N), 30)}")
print(f"informational degrees of freedom N - p = {N - p} (not a divisor of the published RMS)")
print(f"largest residual magnitude = {mp.nstr(max(abs(v) for v in residuals), 20)}")
print(f"recovered intercept coefficient = {mp.nstr(projections[0], 30)} (fixture offset {OFFSET})")
print()

WINDOW = 3
transformed = [sum(observations[k:k + WINDOW]) / WINDOW for k in range(N - WINDOW + 1)]
count = len(transformed)
report("scenario E design", count, FREQ)
transformed_design = normalized(count, FREQ)
transformed_mean = sum(transformed) / count
transformed_sst = sum((value - transformed_mean) ** 2 for value in transformed)
# The transformed design is not orthogonal, so the least-squares coefficients solve
# the Gram system rather than coming from a projection.
transformed_gram = [[dot(column_a, column_b) for column_b in transformed_design]
                    for column_a in transformed_design]
transformed_right = [dot(transformed, column) for column in transformed_design]
transformed_solution = mp.lu_solve(mp.matrix(transformed_gram), mp.matrix(transformed_right))
transformed_coefficients = [transformed_solution[k, 0] for k in range(len(transformed_design))]
transformed_fitted = [sum(transformed_coefficients[k] * column[j]
                          for k, column in enumerate(transformed_design))
                      for j in range(count)]
transformed_residuals = [transformed[j] - transformed_fitted[j] for j in range(count)]
transformed_sse = sum(value * value for value in transformed_residuals)

print("--- scenario E transformed series (trailing window 3, exact real mean)")
print(f"transformed sample count = {count} (N - window + 1)")
print(f"transformed mean = {mp.nstr(transformed_mean, 30)}")
print(f"transformed SST = {mp.nstr(transformed_sst, 30)}")
print(f"transformed SSE = {mp.nstr(transformed_sse, 30)}")
print(f"transformed R-squared = {mp.nstr(1 - transformed_sse / transformed_sst, 30)}")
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
print("- a trailing window maps a tone at frequency f to a tone at the same frequency")
print("  (a geometric sum of the window's unit vectors rescales the amplitude and shifts")
print("  the phase), so the smoothed series stays inside the fitted span and its exact")
print("  R-squared also rounds to one. The transformed design is however NOT orthogonal,")
print("  because the window changes the column inner products without changing the span,")
print("  so the scenario E fixture carries no analytic unit singular-value reference and")
print("  is used to demonstrate independent capability selection, alignment and provenance.")
print("- design entries are not exactly representable in binary64, so production singular")
print("  values are not bitwise 1; the predeclared absolute tolerance 2^-44 * sigma_max")
print("  (T2.6-NUMERICAL-SPEC.md section 5, general rule for N <= 128) is the comparison")
print("  used by the integration fixture.")
