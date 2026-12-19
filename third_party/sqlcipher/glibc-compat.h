/* Force-included by build-libe_sqlcipher.sh and ../audio/linux/make-audio.sh. Built on a current
   distribution, these calls would bind to glibc 2.38 or later and the library would not load on
   Ubuntu 22.04 or Debian 12. The older versions do the same job here, so bind those instead. */
__asm__(".symver fmod, fmod@GLIBC_2.2.5");
__asm__(".symver sqrtf, sqrtf@GLIBC_2.2.5");
__asm__(".symver log10f, log10f@GLIBC_2.2.5");
__asm__(".symver __isoc23_strtol, strtol@GLIBC_2.2.5");
#ifndef KN_OLDER_GLIBC   /* ../audio/linux/older-glibc.c defines this one */
__asm__(".symver __isoc23_strtoul, strtoul@GLIBC_2.2.5");
#endif
