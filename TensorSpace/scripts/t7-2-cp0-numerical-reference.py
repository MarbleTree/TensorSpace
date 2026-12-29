"""T7.2-CP0-R1 independent numerical reference generator.

Planning artefact only.  It has NO dependency on any TensorSpace production
engine: every quantity is recomputed here from the published contract formulas.

Dependencies (standard library plus one pure-python package; the library itself
gains no new runtime dependency):
  * CPython 3.12 (the interpreter the artefact is run with; printed below)
  * fractions  (standard library)
  * mpmath     (version printed below)

Figure labels:
  EXACT      an arbitrary-precision rational statement (exact model arithmetic)
  BINARY64   the design the accepted normalization recurrence actually builds,
             with every binary64 operation simulated exactly (correctly rounded
             Fraction -> double, then correctly rounded double arithmetic)
  MEASURED   a decimal shortened from a 60-significant-digit evaluation

Fraction -> mpmath conversion always goes through numerator/denominator (F139);
mpmath.mpf(Fraction) is never used because it silently falls back to a float.
"""

import sys

import mpmath
from fractions import Fraction as F
from struct import pack, unpack
import math

MP = 60
mpmath.mp.dps = MP

MACHINE_EPSILON = F(2) ** -52
ILL_THRESHOLD = F(2) ** 26
TAU_FACTOR = F(2) ** -45
TAU_KAPPA_FACTOR = F(2) ** -26

UNEXPECTED = []


def mp(v):
    """Exact Fraction -> mpmath conversion (F139)."""
    if isinstance(v, mpmath.mpf):
        return v
    if isinstance(v, str):
        return mpmath.mpf(v)
    if isinstance(v, int):
        v = F(v)
    return mpmath.mpf(v.numerator) / mpmath.mpf(v.denominator)


def dv(v):
    """Exact Fraction -> nearest binary64, returned as an exact Fraction."""
    return F(unpack(">d", pack(">d", float(v)))[0])


def bits(v):
    return "0x%016X" % unpack(">Q", pack(">d", float(v)))[0]


def badd(a, b):
    return dv(F(float(a)) + float(b))


def bsub(a, b):
    return dv(F(float(a)) - float(b))


def bmul(a, b):
    return dv(F(float(a)) * float(b))


def bdiv(a, b):
    return dv(F(float(a)) / float(b))


def fmt(v, digits=25):
    return mpmath.nstr(v, digits)


def jacobi(gram):
    """Independent symmetric eigensolver (Jacobi rotations at MP digits).

    Returns (sorted eigenvalues, residual, sweeps, bound) so that convergence
    is checked rather than assumed: the residual is the largest remaining
    off-diagonal Gram entry plus the largest off-diagonal rotation entry.
    """
    n = len(gram)
    a = [[mp(v) for v in row] for row in gram]
    identity = [[mp(1) if i == j else mp(0) for j in range(n)] for i in range(n)]
    scale = max(abs(v) for row in a for v in row)
    bound = mp(TAU_FACTOR) * mp(max(scale, 1)) * 100
    if n == 1:
        return [a[0][0]], mp(0), 0, bound
    sweeps = 0
    residual = None
    while True:
        sweeps += 1
        off = max(abs(a[i][j]) for i in range(n) for j in range(n) if i != j)
        residual = off
        if residual <= bound or sweeps > 240:
            break
        for p_ in range(n):
            for q_ in range(p_ + 1, n):
                if a[p_][q_] == 0 and a[p_][p_] == a[q_][q_]:
                    continue
                if a[p_][p_] == a[q_][q_]:
                    t = mp(1) / (2 * a[p_][q_]) if a[p_][q_] != 0 else mp(0)
                elif a[p_][q_] == 0:
                    continue
                else:
                    theta = (a[q_][q_] - a[p_][p_]) / (2 * a[p_][q_])
                    t = mpmath.sign(theta) / (abs(theta) + mpmath.sqrt(theta * theta + 1))
                c = 1 / mpmath.sqrt(t * t + 1)
                s = t * c
                for k in range(n):
                    ap, aq = a[k][p_], a[k][q_]
                    a[k][p_] = c * ap - s * aq
                    a[k][q_] = s * ap + c * aq
                for k in range(n):
                    ap, aq = a[p_][k], a[q_][k]
                    a[p_][k] = c * ap - s * aq
                    a[q_][k] = s * ap + c * aq
                for k in range(n):
                    ip, iq = identity[k][p_], identity[k][q_]
                    identity[k][p_] = c * ip - s * iq
                    identity[k][q_] = s * ip + c * iq
    values = sorted((a[i][i] for i in range(n)), reverse=True)
    return [max(v, mp(0)) for v in values], residual, sweeps, bound


def singular_values(design):
    """sigma(A) = sqrt(eigenvalues of A^T A) for an exact (binary64-valued) design."""
    rows, cols = len(design), len(design[0])
    gram = [[sum(design[r][c] * design[r][k] for r in range(rows)) for k in range(cols)]
            for c in range(cols)]
    values, residual, sweeps, bound = jacobi(gram)
    return [mpmath.sqrt(v) for v in values], residual, sweeps, bound


def solve_rational(gram, rhs):
    """Exact rational Gauss-Jordan elimination.

    Returns the solution as exact Fractions, or None when a column is exactly
    zero (an exactly rank-deficient design), where no unique least-squares
    coefficient vector exists.
    """
    n = len(gram)
    rows = [[F(gram[i][j]) for j in range(n)] + [F(rhs[i])] for i in range(n)]
    for col in range(n):
        pivot = None
        for r in range(col, n):
            if rows[r][col] != 0:
                pivot = r
                break
        if pivot is None:
            return None
        rows[col], rows[pivot] = rows[pivot], rows[col]
        lead = rows[col][col]
        for r in range(n):
            if r == col:
                continue
            factor = rows[r][col] / lead
            if factor == 0:
                continue
            for k in range(col, n + 1):
                rows[r][k] -= factor * rows[col][k]
    return [rows[i][n] / rows[i][i] for i in range(n)]


def model_stats(design, ys, coef):
    """Exact residuals and SSE of an exact coefficient vector against an exact design."""
    n, p = len(ys), len(coef)
    resid = [F(ys[r]) - sum(F(design[r][c]) * coef[c] for c in range(p)) for r in range(n)]
    return resid, sum(v * v for v in resid)


def ilogb(v):
    """Binary64 Math.ILogB of a finite non-zero magnitude."""
    return math.frexp(float(v))[1] - 1


def show(name, xs, ys, degree, expect_rank, expect_code, note=""):
    xs = [F(v) for v in xs]
    ys = [F(v) for v in ys]
    n = len(xs)
    p = degree + 1
    print()
    print("=== %s  N=%d  p=%d  degree=%d ===" % (name, n, p, degree))
    print("  INPUT     x = [%s]" % ", ".join(fmt(mp(v), 17) for v in xs))
    print("  INPUT     y = [%s]" % ", ".join(fmt(mp(v), 17) for v in ys))

    xmin, xmax = min(xs), max(xs)
    cx = bdiv(badd(xmin, xmax), 2) if xmin < 0 and xmax > 0 else badd(xmin, bdiv(bsub(xmax, xmin), 2))
    sc = max(abs(bsub(xmin, cx)), abs(bsub(xmax, cx)))
    degenerate = degree == 0 and sc == 0
    if degenerate:
        sc = F(1)
    print("  EXACT     center = %s ; scale = %s%s"
          % (fmt(mp(cx), 22), fmt(mp(sc), 22),
             "  (degree-zero degenerate convention ScaleX = 1)" if degenerate else ""))

    xhat = [bdiv(bsub(v, cx), sc) for v in xs]

    # view 1 - exact mathematical normalization, exact powers
    exact_hat = [(v - cx) / sc for v in xs]
    view_exact = [[F(h) ** j for j in range(p)] for h in exact_hat]
    # view 2 - rounded binary64 abscissa, exact powers of that rounded value
    view_rounded = [[F(h) ** j for j in range(p)] for h in xhat]
    # view 3 - binary64 iterative powers (the accepted design generation)
    view_power = []
    for h in xhat:
        row, w = [], F(1)
        for _ in range(p):
            row.append(w)
            w = bmul(w, h)
        view_power.append(row)
    # view 4 - actual binary64 column normalization of view 3
    norms, sums = [], []
    for c in range(p):
        s, w = F(0), F(0)
        for r in range(n):
            a = abs(view_power[r][c])
            if a == 0:
                continue
            if w < a:
                ratio = bdiv(w, a)
                s = badd(F(1), bmul(bmul(s, ratio), ratio))
                w = a
            else:
                ratio = bdiv(a, w)
                s = badd(s, bmul(ratio, ratio))
        sums.append(s)
        norms.append(bmul(w, dv(F(float(s)) ** F(1, 2))) if s != 0 else F(0))
    design = [[bdiv(view_power[r][c], norms[c]) for c in range(p)] for r in range(n)]

    def delta(a, b):
        return max(abs(a[r][c] - b[r][c]) for r in range(n) for c in range(p))

    print("  VIEWS     exact-math  -> rounded-abscissa max delta = %s" % fmt(mp(delta(view_exact, view_rounded)), 6))
    print("  VIEWS     rounded-abscissa -> binary64-power max delta = %s" % fmt(mp(delta(view_rounded, view_power)), 6))
    print("  VIEWS     binary64-power -> normalized-design max delta = %s" % fmt(mp(delta(view_power, design)), 6))
    print("  BINARY64  column sumSquares = [%s]" % ", ".join(fmt(mp(v), 25) for v in sums))
    print("  BINARY64  column norms      = [%s]" % ", ".join(fmt(mp(v), 25) for v in norms))

    sig, residual, sweeps, bound = singular_values(design)
    sigma_max, sigma_min = sig[0], sig[-1]
    tol = mp(max(n, p)) * mp(MACHINE_EPSILON) * sigma_max
    rank = sum(1 for v in sig if v > tol)
    kappa = sigma_max / sigma_min if sigma_min != 0 else mp("inf")
    print("  CONVERGE  Jacobi residual = %s <= bound %s after %d sweeps : %s"
          % (fmt(residual, 6), fmt(bound, 6), sweeps, residual <= bound))
    if residual > bound:
        UNEXPECTED.append("%s eigensolver did not converge: residual %s > bound %s"
                          % (name, fmt(residual, 6), fmt(bound, 6)))
    print("  BINARY64  sigma(A_s) = [%s]" % ", ".join(fmt(v, 25) for v in sig))
    print("  BINARY64  rankTolerance = max(N,p)*MachineEpsilon*sigma_max = %s" % fmt(tol, 25))
    print("  BINARY64  numericalRank = %d of %d ; margin sigma_min/tolerance = %s"
          % (rank, p, fmt(sigma_min / tol, 16)))
    print("  BINARY64  kappa = %s ; threshold = %s ; kappa > threshold = %s ; kappa/threshold = %s"
          % (fmt(kappa, 18), fmt(mp(ILL_THRESHOLD), 10), kappa > ILL_THRESHOLD,
             fmt(kappa / mp(ILL_THRESHOLD), 8)))

    if rank != expect_rank:
        UNEXPECTED.append("%s rank %d != expected %d" % (name, rank, expect_rank))
    code = "success" if rank == p and not kappa > ILL_THRESHOLD else (
        "curve.rank_deficient" if rank < p else "curve.ill_conditioned")
    if code != expect_code:
        UNEXPECTED.append("%s classification %s != expected %s" % (name, code, expect_code))
    print("  CLASSIFY  computed = %s ; expected = %s ; MATCH = %s" % (code, expect_code, code == expect_code))

    # exact-model least squares in the exact mathematical normalized design
    bex = [sum(view_exact[r][c] * ys[r] for r in range(n)) for c in range(p)]
    gex = [[sum(view_exact[r][c] * view_exact[r][k] for r in range(n)) for k in range(p)]
           for c in range(p)]
    coef_exact = solve_rational(gex, bex)
    if coef_exact is None:
        print("  EXACT     the exact normalized design is rank deficient; no unique model "
              "coefficient vector exists (rank-deficient classification only)")
    else:
        resid_exact, sse_exact = model_stats(view_exact, ys, coef_exact)
        print("  EXACT     chat = [%s]" % ", ".join(fmt(mp(v), 22) for v in coef_exact))
        print("  EXACT     residuals = [%s]" % ", ".join(fmt(mp(v), 22) for v in resid_exact))
        print("  EXACT     SSE = %s ; dof = N - p = %d" % (fmt(mp(sse_exact), 22), n - p))
        print("  MEASURED  RMS(exact model) = %s" % fmt(mpmath.sqrt(mp(sse_exact) / n), 22))

    # reference least squares in the ACTUAL binary64 normalized design
    b64 = [sum(design[r][c] * ys[r] for r in range(n)) for c in range(p)]
    g64 = [[sum(design[r][c] * design[r][k] for r in range(n)) for k in range(p)]
           for c in range(p)]
    coef_b64 = solve_rational(g64, b64)
    if coef_b64 is None:
        print("  BINARY64  the binary64 design is exactly rank deficient; no reference "
              "coefficient vector is defined (classification and rank margin only)")
    else:
        resid_b64, sse_b64 = model_stats(design, ys, coef_b64)
        print("  BINARY64  chat(design) = [%s]" % ", ".join(fmt(mp(v), 22) for v in coef_b64))
        print("  BINARY64  residuals(design) = [%s]" % ", ".join(fmt(mp(v), 22) for v in resid_b64))
        print("  BINARY64  SSE(design) = %s ; RMS = %s"
              % (fmt(mp(sse_b64), 22), fmt(mpmath.sqrt(mp(sse_b64) / n), 22)))

    # response-magnitude reduction and recovery representability
    magnitude = max(abs(v) for v in ys)
    exponent = 0 if magnitude == 0 else ilogb(magnitude)
    scale_response = F(2) ** exponent if (exponent < -1022 or exponent > 0) else F(1)
    print("  POLICY    max|y| = %s ; ILogB = %d ; responseScale = %s"
          % (fmt(mp(magnitude), 22), exponent, fmt(mp(scale_response), 22)))
    recovered = [v / mp(norms[j]) for j, v in enumerate(coef_b64)] if coef_b64 is not None else None
    if recovered is None:
        print("  RECOVER   no recovery reference for a rank-deficient design")
    else:
        largest = max(abs(v) for v in recovered)
        print("  RECOVER   published chat = [%s] ; max|chat| = %s ; representable = %s"
              % (", ".join(fmt(v, 22) for v in recovered), fmt(largest, 22),
                 largest <= mp(F(2) ** 1024 - F(2) ** 971)))
    if note:
        print("  NOTE      %s" % note)
    if coef_b64 is not None:
        print("  TOLERANCE tau_coef = 2^-45*max(1,max|chat|) = %s ; conditioning-scaled 2^-45*kappa*... = %s"
              % (fmt(mp(TAU_FACTOR) * max(1, max(abs(v) for v in coef_b64)), 8),
                 fmt(mp(TAU_FACTOR) * max(1, kappa) * max(1, max(abs(v) for v in coef_b64)), 8)))
    print("  TOLERANCE tau_kappa = 2^-26*max(1,kappa) = %s ; tau_sigma = 2^-26*max(sigma) = %s"
          % (fmt(mp(TAU_KAPPA_FACTOR) * max(1, kappa), 8), fmt(mp(TAU_KAPPA_FACTOR) * max(1, sigma_max), 8)))


def poly(xhat, coef):
    """Exact response vector from exact normalized-basis coefficients."""
    return [sum(F(c) * F(xh) ** j for j, c in enumerate(coef)) for xh in xhat]


def quarter_range(count):
    """Exact xhat grid [-1,1] in 2/(count-1) steps."""
    return [F(-1) + F(2) * r / (count - 1) for r in range(count)]


print("T7.2-CP0-R1 numerical reference output")
print("python  : %s" % sys.version.split()[0])
print("mpmath  : %s" % mpmath.__version__)
print("digits  : %d" % MP)
print("MachineEpsilon = %s ; IllConditioningThreshold = %s ; 2^-45 = %s ; 2^-26 = %s"
      % (fmt(mp(MACHINE_EPSILON), 25), fmt(mp(ILL_THRESHOLD), 10),
         fmt(mp(TAU_FACTOR), 25), fmt(mp(TAU_KAPPA_FACTOR), 25)))

show("D0-CONST", [0, 1, 2], [4, 4, 4], 0, 1, "success")
show("D0-NONCONST", [0, 1, 2], [1, 3, 5], 0, 1, "success")
show("D0-DEGEN", [1, 1, 1], [2, 3, 4], 0, 1, "success",
     "degree-zero degenerate convention: computed scale 0 replaced by ScaleX = 1")
show("P1", [0, 1, 2, 3, 4], [1, 2, 1, -2, -7], 2, 3, "success")
show("CUB1", [0, 1, 2, 3, 4], poly(quarter_range(5), [2, 1, -2, 4]), 3, 4, "success")
show("HI1", [0, 1, 2, 3, 4, 5, 6, 7, 8], poly(quarter_range(9), [1, -2, 3, -1, 2, -3, 1]),
     6, 7, "success")
show("IRR1", [2, 0, 4, 4, 1], [1, 1, -7, -7, 2], 2, 3, "success")
show("OFF1", [10 ** 12, 10 ** 12 + F(1, 4), 10 ** 12 + F(1, 2), 10 ** 12 + F(3, 4), 10 ** 12 + 1],
     [1, 2, 1, -2, -7], 2, 3, "success")
show("RDEF1", [0, 1, 1, 1, 0], [1, 2, 3, 4, 5], 2, 2, "curve.rank_deficient")
show("COND1", [0, 1, 1 + 2 ** -30], [1, 2, 3], 2, 3, "curve.ill_conditioned",
     "exact-math abscissa (2^30-1)/(2^30+1) vs binary64 1-2^-29; assertions use the binary64 design")
show("L1PRES", [-1, 0, 1, 2, 3], [3, 2, 1, 0, -1], 1, 2, "success",
     "degree-one preservation: the generalized path must reduce to the accepted path")

# F138: subnormal fixture with nonzero coefficients and minimum-subnormal bounds
U = F(2) ** -1074
show("SUB1", [-1, "-0.5", "0.5", 1], [6 * U, 4 * U, 6 * U, 10 * U], 2, 3, "success",
     "u = double.Epsilon; expected published coefficients [4u, 2u, 4u], all nonzero subnormals")
show("ZERO2", [-1, "-0.5", "0.5", 1], [0, 0, 0, 0], 2, 3, "success",
     "all-zero responses: exact zero-coefficient recovery is admitted, not a failure")
show("LARGE1", [-1, "-0.5", "0.5", 1],
     poly([F(-1), F(-1, 2), F(1, 2), 1], [F("0.5e308"), F("0.5e308"), F("0.25e308")]), 2, 3, "success",
     "successful large-finite-response quadratic; recovery must stay representable")
show("NOISY1", [0, 1, 2, 3, 4, 5, 6],
     [b + n for b, n in zip(poly(quarter_range(7), [2, 3, F("1.5")]),
                            [F(1, 4), F(-1, 2), F(1, 4), 0, F(-1, 4), F(1, 2), F(-1, 4)])],
     2, 3, "success", "noisy overdetermined quadratic; residuals and SSE are exact rationals")

DBL_MAX = F(2) ** 1024 - F(2) ** 971
show("NRC2", [-1, "-0.5", "0.5", 1], [DBL_MAX, -DBL_MAX, -DBL_MAX, DBL_MAX], 2, 3, "success",
     "DBL_MAX responses; the recovery itself is non-representable (witness below)")

print()
print("=== magnitude and recovery witnesses ===")
print("DBL_MAX = %s ; u = double.Epsilon = %s" % (fmt(mp(DBL_MAX), 25), fmt(mp(U), 25)))
print("E-1     (6/5)*DBL_MAX = %s ; recorded 2.1328730305542841e308 delta = %s"
      % (fmt(mp(F(6, 5) * DBL_MAX), 30), fmt(mp(F(6, 5) * DBL_MAX) - mp("2.1328730305542841e308"), 6)))

# SUB1 expected coefficients are exact integer multiples of u: assert exact equality
sub_expected = [4 * U, 2 * U, 4 * U]
print("SUB1      expected published chat = [%s]" % ", ".join(fmt(mp(v), 25) for v in sub_expected))
print("SUB1      every expected coefficient is a nonzero integer multiple of u, so the")
print("          acceptance bound is the minimum-subnormal unit itself: exact equality,")
print("          tolerance 0*u = 0 (a relative 2^-45 product would underflow to zero here)")

# NRC2 recovery witness: the exact least-squares coefficients exceed DBL_MAX
nrc = [F(-5, 3) * DBL_MAX, F(0), F(8, 3) * DBL_MAX]
print("NRC2      exact chat = [%s] ; max|chat| = %s ; DBL_MAX = %s ; representable = %s"
      % (", ".join(fmt(mp(v), 22) for v in nrc), fmt(mp(max(abs(v) for v in nrc)), 22),
         fmt(mp(DBL_MAX), 22), max(abs(v) for v in nrc) <= DBL_MAX))
print("NRC2      1.2*DBL_MAX = %s (the recorded 2.1328730305542841e308 is an approximation)"
      % fmt(mp(F(6, 5) * DBL_MAX), 25))

print()
print("=== resource model v3 admission boundaries (independently recalculated) ===")
BUDGET = 1048576


def mfit(n, p, retention=0):
    base = (16 * p + 80) * n + 8 * p * p + 184 * p + 2088
    return base + (0 if retention == 0 else (112 if retention == 1 else 8 * p + 128))


def mfit_v3(n, p, retention=0):
    return 88 * n + 24 * n * p + 40 * p * p + 104 * p + 2296 + (
        0 if retention == 0 else (112 if retention == 1 else 8 * p + 128))


def wfit_v3(n, p):
    return (3 * p * p + 17 * p + 74) * n + 6 * p ** 3 + 3 * p * p + 19 * p + 145


def checkpoint_calls(p, n, attempt):
    """CheckExecution invocations of the shared kernel at degree p-1."""
    return n * p + 9 * n + 3 * p + 11 + (1 if attempt else 0)


def boundary(f, budget):
    n = 2
    while f(n + 1) <= budget:
        n += 1
    return n


for degree in (0, 1, 2, 3, 6, 10):
    p = degree + 1
    n = boundary(lambda k: mfit_v3(k, p), BUDGET)
    na = boundary(lambda k: mfit_v3(k, p) + 800, BUDGET)
    print("d=%2d p=%2d  M_fit v3 = 88N+24Np+40p^2+104p+2296 ; Fit admitted N=%d -> %d ; rejected N=%d -> %d"
          % (degree, p, n, mfit_v3(n, p), n + 1, mfit_v3(n + 1, p)))
    print("             M_attempt v3 = M_fit+800 ; Attempt admitted N=%d -> %d ; rejected N=%d -> %d (Fit admits %d at %d)"
          % (na, mfit_v3(na, p) + 800, na + 1, mfit_v3(na + 1, p) + 800,
             na + 1, mfit_v3(na + 1, p)))
    print("             W_fit v3 = (3p^2+17p+74)N+6p^3+3p^2+19p+145 ; N=%d -> %d ; N=%d -> %d"
          % (max(2, p), wfit_v3(max(2, p), p), max(2, p) + 1, wfit_v3(max(2, p) + 1, p)))
    print("             checkpoint invocations Fit = Np+9N+3p+11 ; N=%d -> %d ; Attempt = +1 -> %d"
          % (max(2, p), checkpoint_calls(p, max(2, p), False), checkpoint_calls(p, max(2, p), True)))
    if degree == 1:
        print("             accepted v2 for comparison: M_fit = 112N+2488 ; Fit admitted N=%d -> %d ; rejected N=%d -> %d"
              % (boundary(lambda k: 112 * k + 2488, BUDGET), mfit(boundary(lambda k: 112 * k + 2488, BUDGET), 2),
                 boundary(lambda k: 112 * k + 2488, BUDGET) + 1,
                 mfit(boundary(lambda k: 112 * k + 2488, BUDGET) + 1, 2)))
        print("             accepted v2 attempt: 112N+3288 ; admitted N=%d -> %d ; rejected N=%d -> %d"
              % (boundary(lambda k: 112 * k + 3288, BUDGET), 112 * boundary(lambda k: 112 * k + 3288, BUDGET) + 3288,
                 boundary(lambda k: 112 * k + 3288, BUDGET) + 1,
                 112 * (boundary(lambda k: 112 * k + 3288, BUDGET) + 1) + 3288))

for degree, p in ((2, 3),):
    for retention, label in ((1, "Extrema"), (2, "FullArray")):
        n = boundary(lambda k: mfit_v3(k, p, retention), BUDGET)
        print("d=%2d p=%2d %-9s M_fit v3 = 88N+24Np+40p^2+104p+2296+retention ; admitted N=%d -> %d ; rejected N=%d -> %d"
              % (degree, p, label, n, mfit_v3(n, p, retention), n + 1, mfit_v3(n + 1, p, retention)))

print()
print("=== v3 work figures for the fixture shapes (work is asserted at equality) ===")
for degree, n in ((0, 3), (1, 5), (2, 5), (3, 5), (6, 9), (2, 4), (2, 7)):
    p = degree + 1
    print("d=%d N=%2d p=%2d  W_fit = %d ; W_attempt = %d ; W_evalScalar = %d ; W_evalBatch(N) = %d"
          % (degree, n, p, wfit_v3(n, p), wfit_v3(n, p) + 2 * n + 38, 2 * p + 5, (2 * p + 5) * n + 32))
    print("             checkpoint invocations Fit = %d ; Attempt = %d"
          % (checkpoint_calls(p, n, False), checkpoint_calls(p, n, True)))

print()
print("=== summary ===")
if UNEXPECTED:
    print("UNEXPECTED RESULTS:")
    for line in UNEXPECTED:
        print("  %s" % line)
    raise SystemExit(1)
print("all internal consistency, convergence and expected-classification checks passed")
