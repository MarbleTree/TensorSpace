"""
T6.3.0 independent reference generator for the F28 conjugate-symmetry acceptance
contract (TensorSpace).

Three oracles are evaluated for every fixture:

  1. oracle_exponent_only - the F28-invalid comparison still written in
     T6-FOURIER-CONTRACTS.md section 4 (exponent-only comparison of the residual
     against the tolerance). Reproduced so the divergence evidence is auditable.
  2. oracle_contract      - the replacement contract proposed by
     T6.3.0-NUMERICAL-REFINEMENT.md:
       rho   = overflow-safe complex 2-norm of (a.re - b.re, a.im + b.im)
       sigma = max of the four component magnitudes
       tau   = absTol + (relTol * sigma) with one checked addition
       accept iff rho <= tau in binary64 (inclusive boundary)
  3. oracle_exact         - exact rational arithmetic (fractions.Fraction) over the
     mathematical values of the finite inputs, i.e. the true relation
       sqrt(dr^2 + di^2) <= absTol + relTol * sigma
     with no rounding and no overflow.

Only oracle_contract is compared against oracle_exact; oracle_exponent_only exists
to demonstrate the defect. No production code is involved.

Exact values are displayed to 40 significant digits with mpmath; the exact decisions
themselves are computed with Fraction and are therefore exact.

Run:  python t6-3-0-conjugate-symmetry-reference.py
"""

import math
import sys
from fractions import Fraction

import mpmath

mpmath.mp.dps = 40

DBL_MAX = 1.7976931348623157e308
DBL_TRUE_MIN = 5e-324


def bit_increment(x):
    return math.nextafter(x, math.inf)


def bit_decrement(x):
    return math.nextafter(x, -math.inf)


def magnitude(re, im):
    """Overflow-safe complex 2-norm (T6-NUMERICAL-SPEC section 8 strategy)."""
    a = abs(re)
    b = abs(im)
    if a == math.inf or b == math.inf:
        return math.inf
    if a >= b:
        large, small = a, b
    else:
        large, small = b, a
    if large == 0.0:
        return 0.0
    ratio = small / large
    return large * math.sqrt(1.0 + ratio * ratio)


def ilogb(x):
    if x == 0.0:
        return -1075
    return math.floor(math.log2(x))


def fmt(x):
    if x is None:
        return "n/a"
    if x == math.inf:
        return "+Inf"
    if x == -math.inf:
        return "-Inf"
    return "%r  (%s)" % (x, float.hex(x))


def exact_text(fraction):
    value = mpmath.mpf(fraction.numerator) / mpmath.mpf(fraction.denominator)
    return mpmath.nstr(value, 40)


def margin_text(rho_sq, tau):
    diff = rho_sq - tau * tau
    if diff == 0:
        return "exact margin rho^2 - tau^2 = 0 (boundary equality)"
    sign = "+" if diff > 0 else "-"
    return "exact margin rho^2 - tau^2 = %s2^%.1f" % (
        sign, math.log2(abs(diff.numerator)) - math.log2(diff.denominator))


class Pair:
    def __init__(self, a_re, a_im, b_re, b_im):
        self.re, self.im, self.bre, self.bim = a_re, a_im, b_re, b_im


def contract_pair(p, abs_tol, rel_tol):
    dr = p.re - p.bre
    di = p.im + p.bim
    if not math.isfinite(dr) or not math.isfinite(di):
        return "FAIL nonrepresentable residual", None, None, None
    rho = magnitude(dr, di)
    sigma = max(abs(p.re), abs(p.im), abs(p.bre), abs(p.bim))
    tau = abs_tol + rel_tol * sigma
    if math.isinf(tau):
        return "FAIL nonrepresentable tolerance", rho, sigma, None
    if not math.isfinite(rho):
        return "FAIL nonrepresentable residual", rho, sigma, tau
    return ("ACCEPT" if rho <= tau else "REJECT"), rho, sigma, tau


def contract_self(re, im, abs_tol, rel_tol):
    rho = abs(im)
    sigma = max(abs(re), abs(im))
    tau = abs_tol + rel_tol * sigma
    if math.isinf(tau):
        return "FAIL nonrepresentable tolerance", rho, sigma, None
    return ("ACCEPT" if rho <= tau else "REJECT"), rho, sigma, tau


def exponent_only_pair(p, abs_tol, rel_tol):
    dr = p.re - p.bre
    di = p.im + p.bim
    if not math.isfinite(dr) or not math.isfinite(di):
        return "FAIL nonrepresentable residual", None, None, None
    rho = magnitude(dr, di)
    sigma = max(abs(p.re), abs(p.im), abs(p.bre), abs(p.bim))
    tau = abs_tol + rel_tol * sigma
    if math.isinf(tau):
        return "FAIL nonrepresentable tolerance", rho, sigma, None
    e_resid = max(ilogb(abs(dr)), ilogb(abs(di)))
    return ("ACCEPT" if e_resid <= ilogb(tau) else "REJECT"), rho, sigma, tau


def exponent_only_self(re, im, abs_tol, rel_tol):
    rho = abs(im)
    sigma = max(abs(re), abs(im))
    tau = abs_tol + rel_tol * sigma
    if math.isinf(tau):
        return "FAIL nonrepresentable tolerance", rho, sigma, None
    return ("ACCEPT" if ilogb(abs(im)) <= ilogb(tau) else "REJECT"), rho, sigma, tau


def exact_pair(p, abs_tol, rel_tol):
    dr = Fraction(p.re) - Fraction(p.bre)
    di = Fraction(p.im) + Fraction(p.bim)
    rho_sq = dr * dr + di * di
    sigma = max(abs(Fraction(p.re)), abs(Fraction(p.im)),
                abs(Fraction(p.bre)), abs(Fraction(p.bim)))
    tau = Fraction(abs_tol) + Fraction(rel_tol) * sigma
    return rho_sq, tau


def exact_self(re, im, abs_tol, rel_tol):
    rho_sq = Fraction(im) * Fraction(im)
    sigma = max(abs(Fraction(re)), abs(Fraction(im)))
    tau = Fraction(abs_tol) + Fraction(rel_tol) * sigma
    return rho_sq, tau


def exact_decision(rho_sq, tau):
    return "ACCEPT" if rho_sq <= tau * tau else "REJECT"


def disposition(decision):
    """A nonrepresentable-residual or nonrepresentable-tolerance failure rejects."""
    return "ACCEPT" if decision == "ACCEPT" else "REJECT"

FIXTURES = [
    ("B1", "exact equality at the boundary", "pair",
     (1.5, 0.0, -1.5, 0.0), 3.0, 0.0, "ACCEPT"),
    ("B2", "unequal values sharing one binary exponent (absolute tolerance)", "pair",
     (1.5, 0.0, -1.5, 0.0), bit_decrement(3.0), 0.0, "REJECT"),
    ("B3", "unequal values sharing one binary exponent (relative tolerance)", "pair",
     (1.5, 0.0, -1.5, 0.0), 0.0, bit_decrement(2.0), "REJECT"),
    ("B4", "one ULP above the acceptance boundary", "pair",
     (1.5, 0.0, -(1.5 + 2.0 ** -51), 0.0), 3.0, 0.0, "REJECT"),
    ("B5", "one ULP below the acceptance boundary", "pair",
     (1.5, 0.0, -1.5, 0.0), bit_increment(3.0), 0.0, "ACCEPT"),
    ("B6", "boundary equality with a nonzero scale", "pair",
     (0.5, 0.0, -0.5, 0.0), 1.0, 0.0, "ACCEPT"),
    ("Z1", "zero residual, zero tolerance", "pair",
     (3.0, -4.0, 3.0, 4.0), 0.0, 0.0, "ACCEPT"),
    ("Z2", "signed-zero residual and zero scale", "pair",
     (-0.0, 0.0, 0.0, -0.0), 0.0, 0.0, "ACCEPT"),
    ("Z3", "nonzero residual, zero tolerance", "pair",
     (1.0, 0.0, -1.0, 0.0), 0.0, 0.0, "REJECT"),
    ("S1", "subnormal residual at boundary equality", "pair",
     (DBL_TRUE_MIN, 0.0, -DBL_TRUE_MIN, 0.0), 0.0, 2.0, "ACCEPT"),
    ("S2", "subnormal relative-tolerance term flushed to zero", "pair",
     (DBL_TRUE_MIN, 0.0, -DBL_TRUE_MIN, 0.0), 0.0, DBL_TRUE_MIN, "REJECT"),
    ("S3", "subnormal absolute tolerance at equality", "pair",
     (DBL_TRUE_MIN, 0.0, 0.0, 0.0), DBL_TRUE_MIN, 0.0, "ACCEPT"),
    ("S4", "subnormal absolute tolerance one ULP short", "pair",
     (1e-323, 0.0, 0.0, 0.0), DBL_TRUE_MIN, 0.0, "REJECT"),
    ("X1", "maximum finite components, exactly symmetric", "pair",
     (DBL_MAX, 0.0, DBL_MAX, 0.0), 0.0, 0.0, "ACCEPT"),
    ("X2", "overflowing residual component", "pair",
     (DBL_MAX, 0.0, -DBL_MAX, 0.0), DBL_MAX, 0.0,
     "FAIL nonrepresentable residual"),
    ("X3", "finite components, nonrepresentable norm", "pair",
     (1.4381545078898526e+308, 1.4381545078898526e+308,
      1.4381545078898526e+308, 1.4381545078898526e+308), DBL_MAX, 0.0,
     "FAIL nonrepresentable residual"),
    ("X4", "overflowing residual with zero tolerance", "pair",
     (DBL_MAX, DBL_MAX, -DBL_MAX, -DBL_MAX), 0.0, 0.0,
     "FAIL nonrepresentable residual"),
    ("X5", "overflowing tolerance expression, exact relation would accept", "pair",
     (DBL_MAX, 0.0, DBL_MAX, 0.0), DBL_MAX, 2.0, "FAIL nonrepresentable tolerance"),
    ("X6", "tolerance saturates without overflow", "pair",
     (1.0, 0.0, -1.0, 0.0), DBL_MAX, 2.0, "ACCEPT"),
    ("P1", "DC bin with exactly zero imaginary part", "self",
     (8.0, 0.0), 0.0, 0.0, "ACCEPT"),
    ("P2", "DC bin with nonzero imaginary part and zero tolerance", "self",
     (8.0, 1e-6), 0.0, 0.0, "REJECT"),
    ("P3", "Nyquist bin one ULP above the boundary", "self",
     (1.5, 3.0 + 2.0 ** -51), 3.0, 0.0, "REJECT"),
    ("P4", "Nyquist bin at boundary equality", "self",
     (1.5, 3.0), 3.0, 0.0, "ACCEPT"),
    ("P5", "Nyquist bin with a relative tolerance", "self",
     (1.5, 3.0), 0.0, 2.0, "ACCEPT"),
    ("P6", "self-paired bin with relTol = 1 (vacuous check)", "self",
     (1.5, 3.0), 0.0, 1.0, "ACCEPT"),
]


def main():
    print("T6.3.0 F28 conjugate-symmetry reference output")
    print("generated by t6-3-0-conjugate-symmetry-reference.py "
          "(Python %s, IEEE binary64)" % sys.version.split()[0])
    print("DBL_MAX = %r  (%s) ; DBL_TRUE_MIN = %r  (%s) ; u = 2^-53"
          % (DBL_MAX, float.hex(DBL_MAX), DBL_TRUE_MIN, float.hex(DBL_TRUE_MIN)))
    print()

    divergences = []
    exponent_only_wrong = []

    print("== A. Pair and self-paired fixtures ==")
    for name, title, kind, payload, abs_tol, rel_tol, expected in FIXTURES:
        print("--- %s %s" % (name, title))
        if kind == "pair":
            p = Pair(*payload)
            dec, rho, sigma, tau = contract_pair(p, abs_tol, rel_tol)
            e_dec, _, _, _ = exponent_only_pair(p, abs_tol, rel_tol)
            rho_sq, tau_exact = exact_pair(p, abs_tol, rel_tol)
            x_dec = exact_decision(rho_sq, tau_exact)
            print("    a / b              = (%s, %s) / (%s, %s)"
                  % (fmt(p.re), fmt(p.im), fmt(p.bre), fmt(p.bim)))
            print("    absTol / relTol    = %s / %s" % (fmt(abs_tol), fmt(rel_tol)))
            print("    rho / sigma / tau  = %s / %s / %s"
                  % (fmt(rho), fmt(sigma), fmt(tau)))
            if rho is not None and math.isfinite(rho):
                print("    ILogB(rho) / ILogB(tau) = %d / %d"
                      % (ilogb(rho),
                         ilogb(tau) if tau is not None and math.isfinite(tau) else -1075))
            print("    exact rho^2 / tau  = %s / %s"
                  % (exact_text(rho_sq), exact_text(tau_exact)))
        else:
            re, im = payload
            dec, rho, sigma, tau = contract_self(re, im, abs_tol, rel_tol)
            e_dec, _, _, _ = exponent_only_self(re, im, abs_tol, rel_tol)
            rho_sq, tau_exact = exact_self(re, im, abs_tol, rel_tol)
            x_dec = exact_decision(rho_sq, tau_exact)
            print("    re / im            = %s / %s" % (fmt(re), fmt(im)))
            print("    absTol / relTol    = %s / %s" % (fmt(abs_tol), fmt(rel_tol)))
            print("    rho / sigma / tau  = %s / %s / %s"
                  % (fmt(rho), fmt(sigma), fmt(tau)))
            print("    ILogB(rho) / ILogB(tau) = %d / %d"
                  % (ilogb(rho),
                     ilogb(tau) if tau is not None and math.isfinite(tau) else -1075))
            print("    exact rho^2 / tau  = %s / %s"
                  % (exact_text(rho_sq), exact_text(tau_exact)))
        print("    %s" % margin_text(rho_sq, tau_exact))
        print("    exponent-only test = %s" % e_dec)
        print("    contract decision  = %s" % dec)
        print("    exact-rational     = %s" % x_dec)
        if disposition(dec) != disposition(x_dec):
            divergences.append((name, dec, x_dec))
        if e_dec != dec:
            exponent_only_wrong.append(name)
        if dec != expected:
            print("    !! expected %s, observed %s" % (expected, dec))
        print()

    print("== B. Fixtures where the exponent-only comparison decides differently ==")
    print("    %s" % ", ".join(exponent_only_wrong))
    print("    count = %d of %d fixtures" % (len(exponent_only_wrong), len(FIXTURES)))
    print()

    print("== C. Contract vs exact-rational divergences ==")
    for name, dec, x_dec in divergences:
        print("    %s: contract %s, exact %s" % (name, dec, x_dec))
    print("    count = %d of %d fixtures" % (len(divergences), len(FIXTURES)))
    print()

    print("== D. Comparison counts per transform length ==")
    for n in (1, 2, 3, 7, 8, 9, 2 ** 29):
        total = n // 2 + 1
        if n == 1:
            selfs = 1
        else:
            selfs = 1 + (1 if n % 2 == 0 else 0)
        pairs = total - selfs
        print("    N = %-12d pairs = %d  self-paired = %d  comparisons = %d"
              % (n, pairs, selfs, total))
    print()

    approx_symmetry()


def inverse_dft(coeffs):
    """Independent naive inverse DFT at 40 significant digits (no production code)."""
    n = len(coeffs)
    out = []
    for j in range(n):
        re = mpmath.mpf(0)
        im = mpmath.mpf(0)
        for k in range(n):
            c_re, c_im = coeffs[k]
            theta = 2 * mpmath.pi * (mpmath.mpf(j * k) / n)
            cr, ci = mpmath.cos(theta), mpmath.sin(theta)
            re += mpmath.mpf(c_re) * cr - mpmath.mpf(c_im) * ci
            im += mpmath.mpf(c_re) * ci + mpmath.mpf(c_im) * cr
        out.append((re / n, im / n))
    return out


def approx_symmetry():
    print("== E. Approximate symmetry: input validation passes, output acceptance fails ==")
    n = 8
    spectrum = [(8.0, 0.0), (2.0, 3.0), (0.0, 0.0), (0.0, 0.0),
                (1.0, 0.0), (0.0, 0.0), (0.0, 0.0), (2.0, -3.0)]
    abs_tol = 1e-5
    alpha = 1.0 / n
    l_n = math.ceil(math.log2(n + 1))
    u = 2.0 ** -53
    m = max(max(abs(re), abs(im)) for re, im in spectrum)
    e_imag = 64.0 * u * l_n * abs(alpha) * n * m
    print("    N = %d, L(N) = %d, M = %g, alpha = %g, C1 = 64, u = 2^-53" % (n, l_n, m, alpha))
    print("    output imaginary acceptance bound E_imag = C1*u*L(N)*|alpha|*N*M = %r" % e_imag)
    print("    input symmetry tolerance absTol = %g, relTol = 0" % abs_tol)
    for delta in (0.0, 1e-13, 1e-6):
        perturbed = list(spectrum)
        perturbed[7] = (2.0, -3.0 + delta)
        worst = 0.0
        for k in range(1, n // 2 + 1):
            a_re, a_im = perturbed[k]
            b_re, b_im = perturbed[n - k]
            worst = max(worst, magnitude(a_re - b_re, a_im + b_im))
        imag = max(abs(v) for _, v in inverse_dft(perturbed))
        imag_text = mpmath.nstr(imag, 12)
        print("    delta = %g" % delta)
        print("      max input symmetry residual rho = %r" % worst)
        print("      input acceptance  rho <= absTol = %s"
              % ("PASS" if worst <= abs_tol else "FAIL"))
        print("      independent naive inverse-DFT max imaginary = %s" % imag_text)
        print("      output acceptance max imag <= E_imag = %s"
              % ("PASS" if imag <= mpmath.mpf(e_imag) else "FAIL"))
    print()


if __name__ == "__main__":
    main()
