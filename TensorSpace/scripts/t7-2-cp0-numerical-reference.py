"""T7.2-CP0-R2 independent numerical reference generator.

Planning artefact only.  It has NO dependency on any TensorSpace production
engine: every quantity is recomputed here from the published contract formulas.
The R2 pass removes the mixed Fraction/mpf arithmetic dependencies (one exact
rational model, mpmath only at print time), computes published-coefficient
bands from recovered coefficients, states binary64 fixture inputs explicitly,
separates design classification from coefficient-recovery classification, and
adds explicit resource-boundary assertions (F140-F143).

Dependencies (standard library plus one pure-python package; the library itself
gains no new runtime dependency):
  * CPython 3.12 (the interpreter the artefact is run with; printed below)
  * fractions  (standard library)
  * mpmath     (version printed below)

Figure labels:
  EXACT      an arbitrary-precision rational statement (exact model arithmetic)
  BINARY64   the design the accepted normalization recurrence actually builds,
             with every binary64 operation simulated exactly: operands are kept
             as exact rationals and every operation is followed by a correctly
             rounded (ties-to-even) binary64 rounding step, so no float()
             intermediate is ever formed (F143)
  PUBLISHED  the model a caller can actually evaluate: the published binary64
             coefficients evaluated by binary64 Horner at the binary64 abscissa
  MEASURED   a decimal shortened from a 60-significant-digit evaluation

Arithmetic discipline (F143): every value is either an exact Fraction (a binary64
value, or an exact rational of one) or an mpmath.mpf at MP digits, and the two
are never combined implicitly - mp() is the only bridge, and it refuses float
operands.  Fraction -> mpmath conversion always goes through numerator/denominator
(F139); mpmath.mpf(Fraction) is never used because it silently falls back to a float.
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

DBL_MAX = F(2) ** 1024 - F(2) ** 971
MIN_SUBNORMAL = F(2) ** -1074
DBL_MIN_NORMAL = F(2) ** -1022

UNEXPECTED = []


def mp(v):
    """Exact rational -> mpmath at MP digits.  The only bridge between the two
    numeric domains; it refuses a bare float so no implicit rounding can hide."""
    if isinstance(v, mpmath.mpf):
        return v
    if isinstance(v, str):
        return mpmath.mpf(v)
    if isinstance(v, float):
        raise TypeError("binary64 inputs must be exact rationals: use d64()")
    if isinstance(v, int):
        v = F(v)
    return mpmath.mpf(v.numerator) / mpmath.mpf(v.denominator)


def rnd(fr):
    """Correctly round an exact rational to the nearest binary64 (ties to even),
    returned as an exact Fraction, or None when the value is not representable.
    Integer arithmetic only: no float() intermediate, so DBL_MAX-scale products
    and quotients neither overflow nor silently become infinities (F143)."""
    if isinstance(fr, mpmath.mpf):
        num, den = fr.as_integer_ratio()
        fr = F(num, den)
    if fr == 0:
        return F(0)
    sign = -1 if fr < 0 else 1
    a = -fr if sign < 0 else fr
    e = a.numerator.bit_length() - a.denominator.bit_length() - 1
    while F(2) ** e > a:
        e -= 1
    while F(2) ** (e + 1) <= a:
        e += 1
    if e > 1023:
        return None
    q = max(e - 52, -1074)
    num, den = a.numerator, a.denominator
    if q >= 0:
        den *= 2 ** q
    else:
        num *= 2 ** -q
    m, rem = divmod(num, den)
    if 2 * rem > den or (2 * rem == den and m % 2 == 1):
        m += 1
    if m == 0:
        return F(0)
    value = F(m) * (F(2) ** q if q >= 0 else F(1, 2 ** -q))
    return sign * value if value <= DBL_MAX else None


def d64(v):
    """A fixture input: the exact binary64 value of the written literal."""
    if isinstance(v, str):
        v = F(v)
    return rnd(F(v))


def bits(v):
    return "0x%016X" % unpack(">Q", pack(">d", float(v)))[0]


def badd(a, b):
    return rnd(F(a) + F(b))


def bsub(a, b):
    return rnd(F(a) - F(b))


def bmul(a, b):
    return rnd(F(a) * F(b))


def bdiv(a, b):
    return rnd(F(a) / F(b)) if b != 0 else None


def bsqrt(v):
    """Correctly rounded binary64 square root of an exact binary64 value."""
    return rnd(mpmath.sqrt(mp(v)))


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


def ilogb_exact(fr):
    """Math.ILogB of a finite non-zero value, from exact integer arithmetic (no float)."""
    a = -fr if fr < 0 else fr
    e = a.numerator.bit_length() - a.denominator.bit_length() - 1
    while F(2) ** e > a:
        e -= 1
    while F(2) ** (e + 1) <= a:
        e += 1
    return e


def scaleb(fr, exponent):
    """Math.ScaleB of an exact value: the correctly rounded binary64 of value*2^exponent."""
    return rnd(fr * (F(2) ** exponent if exponent >= 0 else F(1, 2 ** -exponent)))


def try_rq(scale, coefficient, divisor):
    """Faithful model of the accepted TryRescaleProductQuotient (CurveRegressor line 789):
    a mantissa product/quotient with an exponent split, so no intermediate overflows,
    renormalised, then ScaleB.  Returns (accepted, published value); the accepted rule
    admits an exactly zero coefficient with result 0 and rejects a NONZERO result that
    reconstructed to 0 or a non-finite value (N-14, preserved by F142)."""
    if not (0 < divisor and scale >= 0):
        return False, None
    if scale == 0 or coefficient == 0:
        return True, F(0)
    sign = -1 if coefficient < 0 else 1
    a = -coefficient if sign < 0 else coefficient
    se, ce, de = ilogb_exact(scale), ilogb_exact(a), ilogb_exact(divisor)
    sm = scaleb(scale, -se)
    cm = scaleb(a, -ce)
    dm = scaleb(divisor, -de)
    mantissa = bdiv(bmul(sm, cm), dm)
    exponent = se + ce - de
    while mantissa is not None and mantissa >= 2:
        mantissa = bmul(mantissa, F(1, 2))
        exponent += 1
    while mantissa is not None and mantissa < 1:
        mantissa = bmul(mantissa, 2)
        exponent -= 1
    if mantissa is None:
        return False, None
    result = scaleb(sign * mantissa, exponent)
    return result is not None and result != 0, result


def show(name, xs, ys, degree, expect_rank, expect_design, expect_recovery, note=""):
    xs = [d64(v) for v in xs]
    ys = [d64(v) for v in ys]
    n = len(xs)
    p = degree + 1
    print()
    print("=== %s  N=%d  p=%d  degree=%d ===" % (name, n, p, degree))
    print("  INPUT     x = [%s]  (every entry an exact binary64 value)"
          % ", ".join(fmt(mp(v), 17) for v in xs))
    print("  INPUT     y = [%s]  (every entry an exact binary64 value)"
          % ", ".join(fmt(mp(v), 17) for v in ys))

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
        norms.append(bsqrt(s) if s != 0 else F(0))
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
    design_code = "success" if rank == p and not kappa > ILL_THRESHOLD else (
        "curve.rank_deficient" if rank < p else "curve.ill_conditioned")
    if design_code != expect_design:
        UNEXPECTED.append("%s design classification %s != expected %s"
                          % (name, design_code, expect_design))
    print("  CLASSIFY  design computed = %s ; expected = %s ; MATCH = %s"
          % (design_code, expect_design, design_code == expect_design))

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

    # response-magnitude reduction happens BEFORE the solve in the accepted kernel
    magnitude = max(abs(v) for v in ys)
    exponent = 0 if magnitude == 0 else ilogb_exact(magnitude)
    scale_response = F(2) ** exponent if (exponent < -1022 or exponent > 0) else F(1)
    ys_scaled = [bdiv(v, scale_response) for v in ys]
    print("  POLICY    max|y| = %s ; ILogB = %d ; responseScale = %s ; y_s = y / responseScale = [%s]"
          % (fmt(mp(magnitude), 22), exponent, fmt(mp(scale_response), 22),
             ", ".join(fmt(mp(v), 22) for v in ys_scaled)))

    # reference least squares in the ACTUAL binary64 normalized design, against the
    # scaled responses the backend actually receives
    b64 = [sum(design[r][c] * ys_scaled[r] for r in range(n)) for c in range(p)]
    g64 = [[sum(design[r][c] * design[r][k] for r in range(n)) for k in range(p)]
           for c in range(p)]
    coef_b64 = solve_rational(g64, b64)
    if coef_b64 is None:
        print("  BINARY64  the binary64 design is exactly rank deficient; no reference "
              "coefficient vector is defined (classification and rank margin only)")
    else:
        resid_b64, sse_b64 = model_stats(design, ys_scaled, coef_b64)
        print("  BINARY64  chat(design) = [%s]"
              % ", ".join(fmt(mp(v), 22) for v in coef_b64))
        print("  BINARY64  residuals(design) of the scaled-response system = [%s]"
              % ", ".join(fmt(mp(v), 22) for v in resid_b64))
        print("  BINARY64  SSE(design) = %s ; RMS = %s"
              % (fmt(mp(sse_b64), 22), fmt(mpmath.sqrt(mp(sse_b64) / n), 22)))

    # published coefficients: the accepted overflow-aware recovery of N-14
    published = None
    if coef_b64 is None:
        print("  RECOVER   no recovery reference for a rank-deficient design")
    else:
        outcomes = [try_rq(scale_response, coef_b64[j], norms[j]) for j in range(p)]
        published = [v for _, v in outcomes]
        representable = all(ok for ok, _ in outcomes)
        largest = max((abs(v) for _, v in outcomes if v is not None), default=F(0))
        print("  RECOVER   published chat = [%s] ; max|chat| = %s ; representable = %s"
              % (", ".join("not representable" if v is None else fmt(mp(v), 22) for v in published),
                 fmt(mp(largest), 22), representable))
        recovery_code = "success" if representable else "curve.numerical_failure"
        if recovery_code != expect_recovery:
            UNEXPECTED.append("%s recovery classification %s != expected %s"
                              % (name, recovery_code, expect_recovery))
        print("  CLASSIFY  recovery computed = %s ; expected = %s ; MATCH = %s"
              % (recovery_code, expect_recovery, recovery_code == expect_recovery))
        if representable and coef_exact is not None:
            model = poly_b64(xhat, published)
            resid_pub = [bsub(ys[r], model[r]) for r in range(n)]
            sse_pub = sum(v * v for v in resid_pub)
            print("  PUBLISHED residuals = [%s] ; SSE = %s ; RMS = %s"
                  % (", ".join(fmt(mp(v), 22) for v in resid_pub),
                     fmt(mp(sse_pub), 22), fmt(mp(bsqrt(sse_pub / n)), 22)))
            maxabs = max(abs(v) for v in published)
            tau_ill = mp(TAU_FACTOR) * max(mp(1), kappa) * max(mp(1), mp(maxabs))
            tau_resid = p * tau_ill + mp(TAU_FACTOR) * max(mp(1), mp(magnitude))
            print("  ASSERT    max|published residual - exact-model residual| = %s <= tau_resid_pub = p*tau_coef_ill + 2^-45*max(1,max|y|) = %s : %s"
                  % (fmt(max(abs(mp(resid_pub[r]) - mp(resid_exact[r])) for r in range(n)), 8),
                     fmt(tau_resid, 8),
                     max(abs(mp(resid_pub[r]) - mp(resid_exact[r])) for r in range(n)) <= tau_resid))
            if max(abs(mp(resid_pub[r]) - mp(resid_exact[r])) for r in range(n)) > tau_resid:
                UNEXPECTED.append("%s published residual leaves the sensitivity band" % name)
            sse_bound = 2 * tau_resid * sum(abs(mp(v)) for v in resid_exact) + mp(n) * tau_resid ** 2
            print("  ASSERT    |published SSE - exact-model SSE| = %s <= %s : %s"
                  % (fmt(abs(mp(sse_pub) - mp(sse_exact)), 8), fmt(sse_bound, 8),
                     abs(mp(sse_pub) - mp(sse_exact)) <= sse_bound))
            if abs(mp(sse_pub) - mp(sse_exact)) > sse_bound:
                UNEXPECTED.append("%s published SSE leaves the sensitivity band" % name)
            print("  DISTINGUISH design-space residuals of the reference solution are NOT the "
                  "residuals of the published binary64 model; the two differ by the recovery "
                  "rounding and only the design-space set may be claimed exactly zero.")
    if note:
        print("  NOTE      %s" % note)

    if coef_b64 is not None and n == p:
        print("  ASSERT    square full-rank design (N = p = %d): design-space residuals exactly "
              "zero : %s" % (n, sse_b64 == 0))
        if sse_b64 != 0:
            UNEXPECTED.append("%s square full-rank design has a nonzero design-space SSE" % name)
    if coef_exact is not None and published is not None and all(v is not None for v in published):
        maxabs = max(abs(v) for v in published)
        dev = max(abs(mp(published[j]) - mp(coef_exact[j])) for j in range(p))
        tau_ill = mp(TAU_FACTOR) * max(mp(1), kappa) * max(mp(1), mp(maxabs))
        print("  ASSERT    max|published - exact-model chat| = %s <= tau_coef_ill = %s : %s"
              % (fmt(dev, 8), fmt(tau_ill, 8), dev <= tau_ill))
        if dev > tau_ill:
            UNEXPECTED.append("%s published coefficients leave the conditioning-scaled band" % name)
    if published is not None and all(v is not None for v in published):
        maxabs = max(abs(v) for v in published)
        print("  TOLERANCE tau_coef = 2^-45*max(1,max|published|) = %s (well-conditioned only, "
              "kappa <= 1) ; tau_coef_ill = 2^-45*max(1,kappa)*max(1,max|published|) = %s"
              % (fmt(mp(TAU_FACTOR) * max(F(1), maxabs), 8),
                 fmt(mp(TAU_FACTOR) * max(mp(1), kappa) * max(mp(1), mp(maxabs)), 8)))
    print("  TOLERANCE tau_kappa = 2^-26*max(1,kappa) = %s ; tau_sigma = 2^-26*max(sigma) = %s"
          % (fmt(mp(TAU_KAPPA_FACTOR) * max(1, kappa), 8),
             fmt(mp(TAU_KAPPA_FACTOR) * max(1, sigma_max), 8)))
    return {"name": name, "n": n, "p": p, "xhat": xhat, "ys": ys, "design": design,
            "norms": norms, "coef_b64": coef_b64, "coef_exact": coef_exact,
            "published": published, "kappa": kappa, "sigma": sig, "tol": tol}


def poly(xhat, coef):
    """Exact response vector from exact normalized-basis coefficients (model space)."""
    return [sum(F(c) * F(xh) ** j for j, c in enumerate(coef)) for xh in xhat]


def poly_b64(xhat, coef):
    """binary64 Horner of binary64 coefficients at binary64 abscissae: the response
    vector a fixture can actually write down (F143 - inputs are doubles)."""
    coef = [d64(c) for c in coef]
    out = []
    for h in xhat:
        v = coef[-1]
        for c in reversed(coef[:-1]):
            v = badd(bmul(v, h), c)
        out.append(v)
    return out


def quarter_range(count):
    """Exact xhat grid [-1,1] in 2/(count-1) steps."""
    return [F(-1) + F(2) * r / (count - 1) for r in range(count)]


def grid_b64(count):
    """The same grid as written binary64 abscissae (1/3 is not a binary fraction)."""
    return [d64(v) for v in quarter_range(count)]


print("T7.2-CP0-R2 numerical reference output")
print("python  : %s" % sys.version.split()[0])
print("mpmath  : %s" % mpmath.__version__)
print("digits  : %d" % MP)
print("MachineEpsilon = %s ; IllConditioningThreshold = %s ; 2^-45 = %s ; 2^-26 = %s"
      % (fmt(mp(MACHINE_EPSILON), 25), fmt(mp(ILL_THRESHOLD), 10),
         fmt(mp(TAU_FACTOR), 25), fmt(mp(TAU_KAPPA_FACTOR), 25)))

show("D0-CONST", [0, 1, 2], [4, 4, 4], 0, 1, "success", "success")
show("D0-NONCONST", [0, 1, 2], [1, 3, 5], 0, 1, "success", "success")
show("D0-DEGEN", [1, 1, 1], [2, 3, 4], 0, 1, "success", "success",
     "degree-zero degenerate convention: computed scale 0 replaced by ScaleX = 1")
show("P1", [0, 1, 2, 3, 4], [1, 2, 1, -2, -7], 2, 3, "success", "success")
show("CUB1", [0, 1, 2, 3, 4], poly_b64(grid_b64(5), [2, 1, -2, 4]), 3, 4, "success", "success")
show("HI1", [0, 1, 2, 3, 4, 5, 6, 7, 8], poly_b64(grid_b64(9), [1, -2, 3, -1, 2, -3, 1]),
     6, 7, "success", "success")
show("IRR1", [2, 0, 4, 4, 1], [1, 1, -7, -7, 2], 2, 3, "success", "success")
show("OFF1", [10 ** 12, 10 ** 12 + F(1, 4), 10 ** 12 + F(1, 2), 10 ** 12 + F(3, 4), 10 ** 12 + 1],
     [1, 2, 1, -2, -7], 2, 3, "success", "success")
show("RDEF1", [0, 1, 1, 1, 0], [1, 2, 3, 4, 5], 2, 2, "curve.rank_deficient", "not applicable")
show("COND1", [0, 1, 1 + 2 ** -30], [1, 2, 3], 2, 3, "curve.ill_conditioned", "success",
     "exact-math abscissa (2^30-1)/(2^30+1) vs binary64 1-2^-29; assertions use the binary64 design")
show("L1PRES", [-1, 0, 1, 2, 3], [3, 2, 1, 0, -1], 1, 2, "success", "success",
     "degree-one preservation: the generalized path must reduce to the accepted path")

# F138: subnormal fixture with nonzero coefficients and minimum-subnormal bounds
U = F(2) ** -1074
sub = show("SUB1", [-1, "-0.5", "0.5", 1], [6 * U, 4 * U, 6 * U, 10 * U], 2, 3, "success", "success",
           "u = double.Epsilon; every expected published coefficient is a nonzero subnormal "
           "multiple of u")
show("ZERO2", [-1, "-0.5", "0.5", 1], [0, 0, 0, 0], 2, 3, "success", "success",
     "all-zero responses: exact zero-coefficient recovery is admitted, not a failure")
show("LARGE1", [-1, "-0.5", "0.5", 1],
     poly_b64([-1, "-0.5", "0.5", 1], ["5e307", "5e307", "2.5e307"]), 2, 3, "success", "success",
     "successful large-finite-response quadratic; recovery must stay representable")
show("NOISY1", [0, 1, 2, 3, 4, 5, 6],
     [badd(b, r) for b, r in zip(poly_b64(grid_b64(7), [2, 3, 1.5]),
                                 [F(1, 4), F(-1, 2), F(1, 4), 0, F(-1, 4), F(1, 2), F(-1, 4)])],
     2, 3, "success", "success",
     "noisy overdetermined quadratic; every response is an exact binary64 value")

nrc2 = show("NRC2", [-1, "-0.5", "0.5", 1], [DBL_MAX, -DBL_MAX, -DBL_MAX, DBL_MAX], 2, 3,
            "success", "curve.numerical_failure",
            "design is full rank and well conditioned; only the published recovery is not representable")

print()
print("=== magnitude and recovery witnesses ===")
print("DBL_MAX = %s ; u = double.Epsilon = %s" % (fmt(mp(DBL_MAX), 25), fmt(mp(U), 25)))
print("E-1     (6/5)*DBL_MAX = %s ; recorded 2.1328730305542841e308 delta = %s"
      % (fmt(mp(F(6, 5) * DBL_MAX), 30), fmt(mp(F(6, 5) * DBL_MAX) - mp("2.1328730305542841e308"), 6)))

sub_expected = [4 * U, 2 * U, 4 * U]
print("SUB1      expected published chat = [%s] ; bits = [%s]"
      % (", ".join(fmt(mp(v), 25) for v in sub_expected), ", ".join(bits(v) for v in sub_expected)))
for j in range(3):
    got = sub["published"][j]
    delta = abs(got - sub_expected[j])
    print("SUB1      |published[%d] - expected[%d]| = %s = %s*u <= 1*u : %s ; nonzero = %s"
          % (j, j, fmt(mp(delta), 6), fmt(mp(delta / U), 4), delta <= U, got != 0))
    if delta > U:
        UNEXPECTED.append("SUB1 published coefficient %d leaves the 1*u bound" % j)
    if got == 0:
        UNEXPECTED.append("SUB1 published coefficient %d underflowed to zero (F142 semantics)" % j)
print("SUB1      a relative band is meaningless here: 2^-45*max(1,4u) = %s, which is 1.4e285 times "
      "the largest expected coefficient" % fmt(mp(TAU_FACTOR), 8))

print("NRC2      exact-model chat = [%s] ; max|chat| = %s ; DBL_MAX = %s ; representable = %s"
      % (", ".join(fmt(mp(v), 22) for v in nrc2["coef_exact"]),
         fmt(mp(max(abs(v) for v in nrc2["coef_exact"])), 22), fmt(mp(DBL_MAX), 22),
         max(abs(v) for v in nrc2["coef_exact"]) <= DBL_MAX))
print("NRC2      published recovery = [%s] ; design classification success, recovery "
      "curve.numerical_failure at stage CoefficientRecovery"
      % ", ".join("not representable" if v is None else fmt(mp(v), 22) for v in nrc2["published"]))

print()
print("=== resource model v3 admission boundaries (independently recalculated) ===")
MEMORY_BUDGET = 1_048_576
WORK_BUDGET = 3_000_000
DEFAULT_WORK_BUDGET = 100_000
DEFAULT_MEMORY_BUDGET = 1024 * 1_048_576
MAX_DEGREE = 62


def mfit(n, p, retention=0):
    base = (16 * p + 80) * n + 8 * p * p + 184 * p + 2088
    return base + (0 if retention == 0 else (112 if retention == 1 else 8 * p + 128))


def mfit_v3(n, p, retention=0):
    return 88 * n + 24 * n * p + 40 * p * p + 104 * p + 2296 + (
        0 if retention == 0 else (112 if retention == 1 else 8 * p + 128))


def wfit_v3(n, p, retention=0):
    """(3p^2+17p+75)N + 6p^3+3p^2+11p+147 plus the retention terms: Extrema pays the
    p-1 descending-order validations of P-9, FullArray adds the p array copies."""
    return ((3 * p * p + 17 * p + 75) * n + 6 * p ** 3 + 3 * p * p + 11 * p + 147
            + (0 if retention == 0 else (p - 1 if retention == 1 else 2 * p - 1)))


def checkpoint_calls(p, n, attempt):
    """CheckExecution invocations of the shared kernel at degree p-1."""
    return n * p + 9 * n + 3 * p + 11 + (1 if attempt else 0)


def boundary(f, budget):
    n = 2
    while f(n + 1) <= budget:
        n += 1
    return n


def check_boundary(label, f, budget):
    """Explicit resource-boundary assertion (F143): admission is estimate <= budget,
    so the crossing must be clean - the admitted value inside and the next sample
    count outside."""
    n = boundary(f, budget)
    inside, outside = f(n), f(n + 1)
    ok = inside <= budget and outside > budget
    print("  %-58s admitted N=%d -> %d <= %d ; rejected N=%d -> %d > %d : %s"
          % (label, n, inside, budget, n + 1, outside, budget, ok))
    if not ok:
        UNEXPECTED.append("%s boundary is not a clean crossing" % label)
    return n


for degree in (0, 1, 2, 3, 6, 10):
    p = degree + 1
    print("d=%2d p=%2d  M_fit v3 = 88N+24Np+40p^2+104p+2296 ; W_fit v3 = (3p^2+17p+75)N+6p^3+3p^2+11p+145"
          % (degree, p))
    check_boundary("M_fit v3 (memory, 1 MiB)", lambda k: mfit_v3(k, p), MEMORY_BUDGET)
    check_boundary("M_attempt v3 = M_fit+800 (memory, 1 MiB)", lambda k: mfit_v3(k, p) + 800, MEMORY_BUDGET)
    check_boundary("W_fit v3 (work, 3e6)", lambda k: wfit_v3(k, p), WORK_BUDGET)
    check_boundary("W_attempt v3 = W_fit+2N+38 (work, 3e6)", lambda k: wfit_v3(k, p) + 2 * k + 38, WORK_BUDGET)
    print("             checkpoint invocations Fit = Np+9N+3p+11 ; N=%d -> %d ; Attempt = +1 -> %d"
          % (max(2, p), checkpoint_calls(p, max(2, p), False), checkpoint_calls(p, max(2, p), True)))
    if degree == 1:
        print("             accepted v2 (frozen, unchanged): M_fit = 112N+2488 ; W_fit = 108N+254")
        check_boundary("v2 M_fit (memory, 1 MiB)", lambda k: 112 * k + 2488, MEMORY_BUDGET)
        check_boundary("v2 M_attempt = 112N+3288 (memory, 1 MiB)", lambda k: 112 * k + 3288, MEMORY_BUDGET)
        check_boundary("v2 W_fit = 108N+254 (work, 3e6)", lambda k: 108 * k + 254, WORK_BUDGET)
        check_boundary("v2 W_attempt = 110N+292 (work, 3e6)", lambda k: 110 * k + 292, WORK_BUDGET)

for degree, p in ((2, 3),):
    for retention, label in ((1, "Extrema"), (2, "FullArray")):
        print("d=%2d p=%2d %-9s retention terms: memory +%s ; work +%s"
              % (degree, p, label, "112" if retention == 1 else "8p+128",
                 "p-1" if retention == 1 else "2p-1"))
        check_boundary("M_fit v3 + %s (memory, 1 MiB)" % label,
                       lambda k: mfit_v3(k, p, retention), MEMORY_BUDGET)
        check_boundary("W_fit v3 + %s (work, 3e6)" % label,
                       lambda k: wfit_v3(k, p, retention), WORK_BUDGET)

print()
print("=== the degree ceiling is independent of default-budget admission (F140) ===")
ceil_p = MAX_DEGREE + 1
print("at the ceiling p=%d the minimal admissible fit (N = p = %d) needs M = %d bytes, W = %d units"
      % (ceil_p, ceil_p, mfit_v3(ceil_p, ceil_p), wfit_v3(ceil_p, ceil_p)))
inside_boundary = (mfit_v3(ceil_p, ceil_p) <= MEMORY_BUDGET
                   and wfit_v3(ceil_p, ceil_p) <= WORK_BUDGET)
inside_default = (mfit_v3(ceil_p, ceil_p) <= DEFAULT_MEMORY_BUDGET
                  and wfit_v3(ceil_p, ceil_p) <= DEFAULT_WORK_BUDGET)
print("  admitted under the accepted boundary-test budgets (1 MiB / 3e6) : %s" % inside_boundary)
print("  admitted under the DEFAULT budgets (1024 MiB / 100000 units)   : %s" % inside_default)
if not inside_boundary:
    UNEXPECTED.append("the ceiling degree is not admissible at its minimal sample count")
d = 0
while wfit_v3(max(2, d + 1), d + 1) <= DEFAULT_WORK_BUDGET:
    d += 1
print("  largest degree whose minimal fit is admitted under the default 100000-unit work budget = %d"
      % (d - 1))
print("  asserted: %d < %d, so the ceiling is an engineering policy and not a budget consequence : %s"
      % (d - 1, MAX_DEGREE, d - 1 < MAX_DEGREE))
if not d - 1 < MAX_DEGREE:
    UNEXPECTED.append("the ceiling would coincide with the default budget")

print()
print("=== v3 work figures for the fixture shapes (work is asserted at equality) ===")
for degree, n in ((0, 3), (1, 5), (2, 5), (3, 5), (6, 9), (2, 4), (2, 7)):
    p = degree + 1
    print("d=%d N=%2d p=%2d  W_fit = %d ; W_attempt = %d ; W_evalScalar = %d ; W_evalBatch(N) = %d"
          % (degree, n, p, wfit_v3(n, p), wfit_v3(n, p) + 2 * n + 38, 2 * p + 5, (2 * p + 5) * n + 32))
    print("             retention: Extrema W = %d (+%d) ; FullArray W = %d (+%d)"
          % (wfit_v3(n, p, 1), p - 1, wfit_v3(n, p, 2), 2 * p - 1))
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
