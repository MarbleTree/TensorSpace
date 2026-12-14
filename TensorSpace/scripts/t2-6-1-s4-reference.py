"""T2.6.1 S4 independent reference generator (F80).

Fixture: N = 128, includeLinearTrend = false, frequencies {1/16, 1/16 + 2^-36},
p = 5, no trend, centred coordinates t = j - (N - 1)/2 = j - 63.5.

The reference is produced with mpmath arbitrary-precision arithmetic (120
significant digits) using one-sided Jacobi orthogonalization of the column
normalized design. Math.NET (and therefore the production solver) is never
used as the reference.

Reproduce with:  python t2-6-1-s4-reference.py
"""

import mpmath as mp

mp.mp.dps = 120

N = 128
f1 = mp.mpf(1) / 16
f2 = mp.mpf(1) / 16 + mp.mpf(2) ** -36
center = mp.mpf(N - 1) / 2

# Raw design columns in the production order: intercept, then (cos, sin) per frequency.
columns = []
columns.append([mp.mpf(1) for _ in range(N)])
for frequency in (f1, f2):
	cosine = []
	sine = []
	for j in range(N):
		t = mp.mpf(j) - center
		angle = (2 * mp.pi * frequency) * t
		cosine.append(mp.cos(angle))
		sine.append(mp.sin(angle))
	columns.append(cosine)
	columns.append(sine)

p = len(columns)


def dot(a, b):
	return sum(x * y for x, y in zip(a, b))


raw_norms = [mp.sqrt(dot(c, c)) for c in columns]

# Column normalization exactly as the accepted fitter performs it.
design = [[columns[k][j] / raw_norms[k] for j in range(N)] for k in range(p)]
unit_norms = [mp.sqrt(dot(c, c)) for c in design]

# Intercept orthogonality. Only some of these inner products vanish exactly; see
# the exactness notes at the bottom of the script.
intercept_products = [dot(design[0], design[k]) for k in range(1, p)]

# One-sided Jacobi orthogonalization: the final column norms are the singular values.
work = [list(c) for c in design]
tolerance = mp.mpf("1e-110")
max_sweeps = 200
sweeps = 0
rotations = 0
residual = mp.mpf(0)
while True:
	sweeps += 1
	residual = mp.mpf(0)
	for a_index in range(p):
		for b_index in range(a_index + 1, p):
			alpha = dot(work[a_index], work[b_index])
			beta = dot(work[a_index], work[a_index])
			gamma = dot(work[b_index], work[b_index])
			residual = max(residual, abs(alpha) / mp.sqrt(beta * gamma))
			if alpha == 0:
				# Already orthogonal (a zero-norm column also has alpha == 0 here); a
				# rotation would only add rounding, so the pair is left untouched.
				continue
			# With the column convention a' = c*a - s*b, b' = s*a + c*b, the rotated
			# pair is orthogonal exactly when tan(2 * phi) = 2 * alpha / (gamma - beta),
			# so phi = atan2(2 * alpha, gamma - beta) / 2 is the stable form of that
			# angle and also covers the gamma == beta case.
			phi = mp.atan2(2 * alpha, gamma - beta) / 2
			cosine = mp.cos(phi)
			sine = mp.sin(phi)
			a_column = work[a_index]
			b_column = work[b_index]
			for row in range(N):
				left = a_column[row]
				right = b_column[row]
				a_column[row] = cosine * left - sine * right
				b_column[row] = sine * left + cosine * right
			rotations += 1
	if residual <= tolerance:
		break
	if sweeps >= max_sweeps:
		raise SystemExit("one-sided Jacobi did not reach the 1e-110 orthogonality "
			"residual within " + str(max_sweeps) + " sweeps; no reference is emitted.")

singular_values = sorted((mp.sqrt(dot(c, c)) for c in work), reverse=True)

sigma_max = singular_values[0]
sigma_min = singular_values[-1]

machine_epsilon = mp.mpf("2.2204460492503131e-16")
rank_tolerance = max(N, p) * machine_epsilon * sigma_max
condition_number = sigma_max / sigma_min

trace_identity = sum(value * value for value in singular_values)

print("T2.6.1 S4 independent reference (mpmath, dps = %d, one-sided Jacobi)" % mp.mp.dps)
print("fixture: N = %d, p = %d, includeLinearTrend = false, frequencies = {1/16, 1/16 + 2^-36}" % (N, p))
print("centring: t = j - %s, j = 0..%d" % (center, N - 1))
print("")
print("raw design column norms (before normalization):")
for index, norm in enumerate(raw_norms):
	print("  column %d = %s" % (index, mp.nstr(norm, 40)))
print("")
print("normalized design column norms (must be 1):")
for index, norm in enumerate(unit_norms):
	print("  column %d = %s" % (index, mp.nstr(norm, 40)))
print("")
print("intercept column inner products with every harmonic column:")
for index, value in enumerate(intercept_products, start=1):
	print("  <c0, c%d> = %s" % (index, mp.nstr(value, 20)))
print("  exactness: <c0, c1>, <c0, c2> and <c0, c4> are rounding artefacts of sums that")
print("  vanish exactly (odd symmetry of the centred t set for the sine columns, and a")
print("  full-period geometric series for the 1/16 cosine column); <c0, c3> = 3.314e-10")
print("  does not vanish, because the perturbed frequency 1/16 + 2^-36 breaks the")
print("  intercept/cosine orthogonality. See the exactness notes at the end of the script.")
print("")
print("Jacobi sweeps = %d, rotations = %d, final off-diagonal cosine/sine residual = %s"
	  % (sweeps, rotations, mp.nstr(residual, 5)))
print("trace identity sum(sigma^2) = %s (equals p = %d)" % (mp.nstr(trace_identity, 40), p))
print("")
# Second independent route: eigenvalues of the 5x5 Gram matrix of the normalized
# design, computed with mpmath's own symmetric eigensolver (independent code path
# from the one-sided column Jacobi above).
gram = [[dot(design[r], design[c]) for c in range(p)] for r in range(p)]
gram_residual = max(abs(gram[r][c]) for r in range(p) for c in range(p) if r != c)
gram_eigenvalues = sorted(mp.eigsy(mp.matrix(gram))[0], reverse=True)
gram_singular_values = sorted((mp.sqrt(max(mp.mpf(0), value)) for value in gram_eigenvalues), reverse=True)

print("Gram symmetric-eigensolver cross-check (independent second route):")
print("  Gram off-diagonal maximum = %s" % mp.nstr(gram_residual, 6))
for index, value in enumerate(gram_singular_values):
    print("  sigma[%d] = %s" % (index, mp.nstr(value, 40)))
print("")
print("Gram matrix of the normalized design (unit diagonal, off-diagonal entries):")
for row in range(p):
    for column in range(row + 1, p):
        print("  g[%d,%d] = %s" % (row, column, mp.nstr(dot(design[row], design[column]), 20)))
print("")
print("singular values of the column-normalized design (provider order, descending):")
for index, value in enumerate(singular_values):
	print("  sigma[%d] = %s" % (index, mp.nstr(value, 40)))
print("maximum disagreement between the two independent routes = %s"
	  % mp.nstr(max(abs(a - b) for a, b in zip(singular_values, gram_singular_values)), 5))
print("")
print("derived policy quantities:")
print("  machineEpsilon  = %s" % mp.nstr(machine_epsilon, 25))
print("  rankTolerance   = max(N,p) * epsilon * sigma_max = %s" % mp.nstr(rank_tolerance, 40))
print("  conditionNumber = sigma_max / sigma_min = %s" % mp.nstr(condition_number, 40))
print("")
print("margins (recomputed by this script on every run, not transcribed):")
print("  sigma_min / rankTolerance = %s = 2^%s"
	  % (mp.nstr(sigma_min / rank_tolerance, 10), mp.nstr(mp.log(sigma_min / rank_tolerance, 2), 6)))
absoluteTolerance = mp.mpf(2) ** -44 * sigma_max
print("  acceptance tolerance tau = 2^-44 * sigma_max = %s" % mp.nstr(absoluteTolerance, 10))
print("  sigma_min / tau = %s = 2^%s"
	  % (mp.nstr(sigma_min / absoluteTolerance, 10), mp.nstr(mp.log(sigma_min / absoluteTolerance, 2), 6)))
print("  conditionNumber / 2^26 = %s" % mp.nstr(condition_number / mp.mpf(2) ** 26, 12))

# Exactness notes.
#
# 1. Intercept orthogonality is only partly exact. With t = j - 63.5 (j = 0..127) the
#    centred t set is symmetric about zero, so sum(sin(f * t)) == 0 exactly for every
#    frequency; the printed <c0, c2> and <c0, c4> values (~1e-122) are rounding noise
#    of that exact zero, not small non-zero numbers. For the 1/16 cosine column the
#    terms are one period of a geometric series with ratio exp(i * pi / 8) and ratio^128
#    == 1, so sum(cos(t / 16)) == 0 exactly as well; the printed <c0, c1> (~6e-122) is
#    rounding noise. The perturbed frequency 1/16 + 2^-36 has ratio^128 == exp(2 * pi *i
#    * 2^-29) != 1, so sum(cos((1/16 + 2^-36) * t)) does not vanish: the printed <c0, c3>
#    = 3.3139755573170090181e-10 is a genuine non-zero value (raw sum 2.9994682752e-8
#    divided by the column norm 8.0000000009556972912e0).
#
# 2. Agreement to a finite number of displayed digits is not mathematical exactness.
#    The two independent routes (one-sided column Jacobi and mpmath's symmetric
#    Gram eigensolver) agree to about 1e-112, which is the printed maximum
#    disagreement; the 40 displayed digits of each sigma are truncated, not exact.
#    Only the third sigma is a value the fixture pins exactly: sigma[2] == 1 is what
#    the 120-digit arithmetic reports for a column that is already unit length, and
#    sum(sigma^2) == p == 5 is likewise reported to 120-digit precision, not proof.
#
# 3. The sweep guard is explicit: if the 1e-110 relative off-diagonal residual is not
#    reached within max_sweeps sweeps the script raises and emits no reference, so a
#    committed output file can never come from a non-converged run.
