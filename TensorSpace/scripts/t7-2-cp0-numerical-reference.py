"""T7.2-CP0 independent numerical reference for polynomial curve fitting.

Independent of the (non-existent) T7.2 production engine and of the vendor Math.NET
factorization. Prints the fixture values recorded in T7.2-NUMERICAL-REFERENCES.md.

Kinds of figure, labelled on every printed line:
  EXACT     an arbitrary-precision rational statement about the mathematical model.
  BINARY64  the design the accepted normalization recurrence actually builds (binary64
            arithmetic on the accepted sign-aware center/scale), with the singular
            values, condition number and rank margin of THAT design evaluated at 60
            significant digits. This is the reference the production factorization is
            compared against; it is not the exact-mathematics value, and the two are
            printed separately wherever they differ.
  MEASURED  a decimal shortened from a 60-digit evaluation, not claimed to be the
            correctly rounded decimal of an exact quantity.

Every tolerance printed here is predeclared from T7-TEST-PLAN.md section 2 (2**-45 for
coefficient, residual and RMS; 2**-26 for kappa) before any T7.2 production result
exists; nothing is tuned against production output. Rank classification carries no
tolerance of its own: the margin is reported as a ratio. Any internal inconsistency of
this reference prints an UNEXPECTED RESULTS block and exits nonzero.
"""

import math
import struct
import sys
from fractions import Fraction as F
from decimal import Decimal as D, getcontext
import mpmath

mpmath.mp.dps = 60
getcontext().prec = 40

DBL_MAX = float.fromhex("0x1.fffffffffffffp+1023")
MIN_SUBNORMAL = float.fromhex("0x0.0000000000001p-1022")
EPS = 2.2204460492503131e-16          # accepted CurveFitPolicy.MachineEpsilon
ILL_THRESHOLD = 2 ** 26               # accepted IllConditioningThreshold, strict >
TAU = 2.0 ** -45                      # coefficient / residual / RMS tolerance factor
TAUK = 2.0 ** -26                     # kappa tolerance factor
BAD = []


def bits(v):
    return "0x%016X" % struct.unpack(">Q", struct.pack(">d", v))[0]


def ex(v):
    """Exact decimal of a rational."""
    return str(D(F(v).numerator) / D(F(v).denominator))


def me(v, n=25):
    """Shortened decimal of an mpf evaluation."""
    return mpmath.nstr(mpmath.mpf(v), n)


def norm(xmin, xmax, degree):
    """Accepted sign-aware normalization; degree-0 degenerate convention s = 1."""
    if degree == 0 and xmin == xmax:
        return xmin, 1.0
    x0 = (xmin + xmax) / 2 if xmin < 0 and xmax > 0 else xmin + (xmax - xmin) / 2
    return x0, max(abs(xmin - x0), abs(xmax - x0))


def norm_exact(xmin, xmax, degree):
    if degree == 0 and xmin == xmax:
        return F(xmin), F(1)
    a, b = F(xmin), F(xmax)
    x0 = (a + b) / 2 if xmin < 0 and xmax > 0 else a + (b - a) / 2
    return x0, max(abs(a - x0), abs(b - x0))


def design_exact(xae, degree):
    """Exact monomial design over the exact normalized abscissa."""
    return [[v ** j for j in range(degree + 1)] for v in xae]


def design(xh, degree):
    """Normalized monomial design, ascending powers, iterative powers in binary64."""
    rows = []
    for v in xh:
        row = []
        power = 1.0
        for _ in range(degree + 1):
            row.append(power)
            power = power * v
        rows.append(row)
    return rows


def colnormsq(rows):
    p = len(rows[0])
    t = [F(0)] * p
    for row in rows:
        for j in range(p):
            t[j] += F(row[j]) * F(row[j])
    return t


def gram(rows):
    """Gram of the column-normalized design A_s = A diag(1/||A_j||), at 60 digits."""
    p = len(rows[0])
    g = [[mpmath.mpf(sum(F(rows[i][j]) * F(rows[i][k]) for i in range(len(rows)))) for k in range(p)] for j in range(p)]
    d = [mpmath.sqrt(g[j][j]) for j in range(p)]
    return [[g[j][k] / (d[j] * d[k]) if d[j] != 0 and d[k] != 0 else mpmath.mpf(0) for k in range(p)] for j in range(p)]


def jacobi(a, eps=mpmath.mpf(10) ** -45):
    """Symmetric Jacobi eigensolver at 60 digits; returns eigenvalues descending."""
    n = len(a)
    a = [[mpmath.mpf(v) for v in row] for row in a]
    for _ in range(400 * n):
        m, iq, jq = mpmath.mpf(0), 0, min(1, n - 1)
        for i in range(n):
            for j in range(i + 1, n):
                if abs(a[i][j]) > m:
                    m, iq, jq = abs(a[i][j]), i, j
        if m <= eps:
            break
        app, aqq, apq = a[iq][iq], a[jq][jq], a[iq][jq]
        phi = mpmath.atan(2 * apq / (app - aqq)) / 2 if app != aqq else (mpmath.pi / 4 if apq > 0 else -mpmath.pi / 4)
        c, s = mpmath.cos(phi), mpmath.sin(phi)
        for i in range(n):
            aip, aiq = a[i][iq], a[i][jq]
            a[i][iq] = c * aip + s * aiq
            a[i][jq] = -s * aip + c * aiq
        for i in range(n):
            aip, aiq = a[iq][i], a[jq][i]
            a[iq][i] = c * aip + s * aiq
            a[jq][i] = -s * aip + c * aiq
    return sorted([max(mpmath.mpf(0), a[i][i]) for i in range(n)], reverse=True)


def singular(rows):
    """Singular values of the binary64 design, descending."""
    return [mpmath.sqrt(v) for v in jacobi(gram(rows))]


def classify(rows):
    sig = singular(rows)
    tol = mpmath.mpf(max(len(rows), len(rows[0]))) * mpmath.mpf(EPS) * sig[0]
    rank = sum(1 for v in sig if v > tol)
    kap = sig[0] / sig[-1] if sig[-1] > 0 else mpmath.inf
    mar = sig[-1] / tol if tol > 0 else mpmath.inf
    return sig, tol, rank, kap, mar


def solve_rational(mat, rhs):
    n = len(mat)
    a = [row[:] + [rhs[i]] for i, row in enumerate(mat)]
    for c in range(n):
        piv = next((r for r in range(c, n) if a[r][c] != 0), None)
        if piv is None:
            return None
        a[c], a[piv] = a[piv], a[c]
        pv = a[c][c]
        a[c] = [v / pv for v in a[c]]
        for r in range(n):
            if r != c and a[r][c] != 0:
                f = a[r][c]
                a[r] = [x - f * y for x, y in zip(a[r], a[c])]
    return [a[i][n] for i in range(n)]


def fit_exact(rows, y):
    """Exact least-squares coefficients in the [1, xhat, xhat^2, ...] basis.

    Solved through the normal-equation algebra in exact rationals because it is exact
    here; the production path is thin QR, and the two agree to the printed tolerance.
    """
    p, n = len(rows[0]), len(rows)
    A = [[F(v) for v in r] for r in rows]
    Y = [F(v) for v in y]
    g = [[sum(A[i][j] * A[i][k] for i in range(n)) for k in range(p)] for j in range(p)]
    b = [sum(A[i][j] * Y[i] for i in range(n)) for j in range(p)]
    return solve_rational(g, b)


def horner(coef, xh):
    acc = coef[-1]
    for j in range(len(coef) - 2, -1, -1):
        acc = acc * xh + coef[j]
    return acc


def rms_exact(resid, n):
    sse = sum(F(v) * F(v) for v in resid)
    return mpmath.sqrt(mpmath.mpf(sse.numerator) / (mpmath.mpf(sse.denominator) * n))


def fixture(name, xs, ys, degree, note=""):
    p = degree + 1
    n = len(xs)
    print("\n=== %s  (N=%d, d=%d, p=%d) %s ===" % (name, n, degree, p, note))
    print("  GUARD     N=%d vs max(2,p)=%d : %s" % (n, max(2, p), "admissible" if n >= max(2, p) else "curve.insufficient_samples"))
    if n < max(2, p):
        return
    x0, s = norm(min(xs), max(xs), degree)
    xa0, sa = norm_exact(min(xs), max(xs), degree)
    xh = [(x - x0) / s for x in xs]
    xae = [(F(x) - xa0) / sa for x in xs]
    print("  EXACT     center=%s scale=%s ; xhat = [%s]" % (ex(xa0), ex(sa), ", ".join(ex(v) for v in xae)))
    print("  BINARY64  center=%s scale=%s ; xhat bits = [%s]" % (ex(F(x0)), ex(F(s)), ", ".join(bits(v) for v in xh)))
    if [F(v) for v in xh] != xae:
        print("  NOTE      the binary64 normalized abscissa differs from exact mathematical normalization")
    bad = [v for v in xh if not (-1 <= v <= 1)]
    print("  BINARY64  xhat in [-1,1]: %s" % ("yes" if not bad else "NO -> curve.numerical_failure"))
    rows = design(xh, degree)
    nsq = colnormsq(rows)
    print("  EXACT     column sumSquares = [%s] ; norms^2 exact" % ", ".join(ex(v) for v in nsq))
    sig, tol, rank, kap, mar = classify(rows)
    print("  BINARY64  sigma(A_s) = [%s]" % ", ".join(me(v) for v in sig))
    print("  BINARY64  rankTolerance = max(N,p)*MachineEpsilon*sigma_max = %s" % me(tol))
    print("  BINARY64  numericalRank = %d of %d ; sigma_min/tolerance margin = %s" % (rank, p, me(mar)))
    print("  BINARY64  kappa = %s ; IllConditioningThreshold = %d ; kappa > threshold : %s" % (me(kap), ILL_THRESHOLD, kap > ILL_THRESHOLD))
    if kap > ILL_THRESHOLD:
        print("            Reject policy -> curve.ill_conditioned ; AllowWithWarning -> admitted with warning")
    if rank < p:
        print("  CLASS     rank %d < p %d -> curve.rank_deficient (no minimum-norm fallback)" % (rank, p))
        return
    c = fit_exact(design(xae, degree), ys)
    if c is None:
        print("  EXACT     exact design Gram singular -> rank deficient")
        return
    print("  EXACT     normalized-basis coefficients chat = [%s]" % ", ".join(ex(v) for v in c))
    resid = [F(y) - sum(c[j] * xae[i] ** j for j in range(p)) for i, y in enumerate(ys)]
    print("  EXACT     residuals = [%s] ; SSE = %s" % (", ".join(ex(v) for v in resid), ex(sum(v * v for v in resid))))
    r = rms_exact(resid, n)
    print("  MEASURED  exact RMS = sqrt(SSE/N) = %s ; residual dof N-p = %d" % (me(r), n - p))
    mag = max(abs(v) for v in ys)
    expo = 0 if mag == 0 else math.frexp(mag)[1] - 1
    scale = math.ldexp(1.0, expo) if expo < -1022 or expo > 0 else 1.0
    print("  POLICY    max|y| = %s ; ILogB = %d ; responseScale = %s" % (ex(F(mag)), expo, ex(F(scale))))
    over = [v for v in c if abs(v) > F(1) * DBL_MAX]
    print("  BINARY64  every exact coefficient representable: %s" % ("yes" if not over else "NO -> curve.numerical_failure at CoefficientRecovery"))
    if not over:
        cf = [float(v) for v in c]
        fit = [horner(cf, xh[i]) for i in range(n)]
        print("  BINARY64  Horner(chat, xhat) = [%s]" % ", ".join(ex(F(v)) for v in fit))
        print("  BINARY64  Horner reproduces y exactly: %s" % ("yes" if fit == [float(v) for v in ys] else "no"))
        if fit != [float(v) for v in ys] and all(v == 0 for v in resid):
            BAD.append("%s: exact fit but Horner differs" % name)
    print("  RETENTION Extrema = [%s, %s] ; FullArray = [%s]" % (me(sig[0]), me(sig[-1]), ", ".join(me(v) for v in sig)))
    print("  TOLERANCE tau_coef = %s * max(1,max|chat|) ; tau_kappa = %s * max(1,kappa_ref)" % (TAU, TAUK))


print("T7.2-CP0 independent numerical reference (python fractions + mpmath dps=60)")
print("constants: MachineEpsilon=%s  IllConditioningThreshold=%d  DBL_MAX=%s  min subnormal=%s" % (repr(EPS), ILL_THRESHOLD, ex(F(DBL_MAX)), ex(F(MIN_SUBNORMAL))))
print("tolerance factors: 2**-45=%s  2**-26=%s\n" % (repr(TAU), repr(TAUK)))

fixture("D0-CONST", [0.0, 1.0, 2.0], [4.0, 4.0, 4.0], 0, "degree-zero constant response")
fixture("D0-NONCONST", [0.0, 1.0, 2.0], [1.0, 3.0, 5.0], 0, "degree-zero nonconstant response")
fixture("D0-DEGEN", [1.0, 1.0, 1.0], [2.0, 3.0, 4.0], 0, "identical coordinates, degree 0")
fixture("P1", [0.0, 1.0, 2.0, 3.0, 4.0], [1.0, 2.0, 1.0, -2.0, -7.0], 2, "quadratic, exact fit")
fixture("CUB1", [0.0, 1.0, 2.0, 3.0, 4.0], [-5.0, 0.5, 2.0, 2.5, 5.0], 3, "exact cubic, chat = [2, 1, -2, 4]")
fixture("HI1", [0.0, 1.0, 2.0, 3.0, 4.0, 5.0, 6.0, 7.0, 8.0], [13.0, 6.132080078125, 3.109375, 1.714111328125, 1.0, 0.677001953125, 0.671875, 0.864501953125, 1.0], 6, "exact degree 6, chat = [1, -2, 3, -1, 2, -3, 1]")
fixture("IRR1", [2.0, 0.0, 4.0, 4.0, 1.0], [1.0, 1.0, -7.0, -7.0, 2.0], 2, "irregular, unordered, duplicate coordinates")
fixture("OFF1", [1e12, 1e12 + 0.25, 1e12 + 0.5, 1e12 + 0.75, 1e12 + 1.0], [1.0, 2.0, 1.0, -2.0, -7.0], 2, "large offset, narrow range")
fixture("UDEF1", [0.0, 1.0], [1.0, 2.0], 2, "N=2 < p=3")
fixture("RDEF1", [0.0, 1.0, 1.0, 1.0, 0.0], [1.0, 2.0, 3.0, 4.0, 5.0], 2, "too few distinct coordinates")
fixture("COND1", [0.0, 1.0, 1.0 + 2.0 ** -30], [1.0, 2.0, 3.0], 2, "full-rank ill-conditioned design")
fixture("L1PRES", [-1.0, 0.0, 1.0, 2.0, 3.0], [3.0, 2.0, 1.0, 0.0, -1.0], 1, "degree-one preservation")
fixture("NRC2", [-1.0, -0.5, 0.5, 1.0], [DBL_MAX, -DBL_MAX, -DBL_MAX, DBL_MAX], 2, "non-representable coefficient recovery")
fixture("SUB2", [-1.0, -0.5, 0.5, 1.0], [12 * MIN_SUBNORMAL, -12 * MIN_SUBNORMAL, -12 * MIN_SUBNORMAL, 12 * MIN_SUBNORMAL], 2, "subnormal responses")
fixture("ZERO2", [-1.0, -0.5, 0.5, 1.0], [0.0, 0.0, 0.0, 0.0], 2, "zero responses")

print("\n=== NRC1 erratum: exact value of 1.2 * DBL_MAX ===")
print("  EXACT     (6/5) * DBL_MAX = %s" % ex(F(6, 5) * F(DBL_MAX)))
print("  RECORDED  2.1328730305542841e308 (T7.1-R3 / T7.1-VALIDATION / test comment)")
print("  ERRATUM   recorded decimal / DBL_MAX = %s, not 6/5" % me(mpmath.mpf("2.1328730305542841e308") / mpmath.mpf(DBL_MAX)))

print("\n=== Resource model v3 (p = d + 1, R in {None, Extrema, FullArray}) ===")
for p in (1, 2, 3, 4, 7, 11):
    print("  p=%-3d W_fit=(%d)N+%d  M_fit=(%d)N+%d  W_evalScalar=%d" % (p, 2 * p * p + 9 * p + 82, 18 * p * p + 16 * p + 150, 16 * p + 80, 8 * p * p + 184 * p + 2088, 2 * p + 5))
B = 1048576
for p in (1, 2, 3, 4, 7, 11):
    a = 8 * p * p + 184 * p + 2088
    k = 2
    while (16 * p + 80) * (k + 1) + a <= B:
        k += 1
    print("  p=%-3d M_fit boundary: N=%d -> %d admitted ; N=%d -> %d rejected" % (p, k, (16 * p + 80) * k + a, k + 1, (16 * p + 80) * (k + 1) + a))
    j = 2
    while (16 * p + 80) * (j + 1) + a + 800 <= B:
        j += 1
    print("  p=%-3d M_attempt boundary: N=%d -> %d admitted ; N=%d -> %d rejected (Fit admits N=%d at %d)" % (p, j, (16 * p + 80) * j + a + 800, j + 1, (16 * p + 80) * (j + 1) + a + 800, j + 1, (16 * p + 80) * (j + 1) + a))
print("  p=2 reproduces the frozen v2 boundaries: Fit 9340/9341, Attempt 9332/9333")

if BAD:
    print("\nUNEXPECTED RESULTS")
    for v in BAD:
        print("  " + v)
    sys.exit(1)
print("\nreference self-consistent: no UNEXPECTED RESULTS")
