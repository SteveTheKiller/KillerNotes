/* Linked into the native build, so it also runs on Debian 12 and Ubuntu 22.04 when it is built on something newer.
   glibc 2.38 gave fmod and fmodf a new version and 2.43 did the same for the single precision functions below, and
   linking there ties the app to it. Every x64 glibc still has the first version of each, so calls go there. The
   project file passes the --wrap options that send them here. */
__asm__(".symver first_fmod, fmod@GLIBC_2.2.5");
double first_fmod(double x, double y);
double __wrap_fmod(double x, double y) { return first_fmod(x, y); }

#define ONE(name) \
    __asm__(".symver first_" #name ", " #name "@GLIBC_2.2.5"); \
    float first_##name(float x); \
    float __wrap_##name(float x) { return first_##name(x); }
#define TWO(name) \
    __asm__(".symver first_" #name ", " #name "@GLIBC_2.2.5"); \
    float first_##name(float x, float y); \
    float __wrap_##name(float x, float y) { return first_##name(x, y); }

TWO(fmodf)
TWO(atan2f)
ONE(acosf)
ONE(acoshf)
ONE(asinf)
ONE(atanhf)
ONE(coshf)
ONE(log10f)
ONE(sinhf)
