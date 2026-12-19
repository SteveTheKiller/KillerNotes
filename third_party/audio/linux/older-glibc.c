/* The C++ library inside ggml-base was built on the system that builds this, and it calls two functions that
   Ubuntu 22.04's glibc 2.35 does not have. The header can't reach what is built already, so here they are. */
#include <stdint.h>
#include <stdlib.h>
#include <unistd.h>

/* For std::random_device, from the same source in the kernel. */
__attribute__((visibility("hidden"))) uint32_t arc4random(void)
{
    uint32_t value;
    if (getentropy(&value, sizeof value) != 0) abort();
    return value;
}

/* The newer one also reads binary numbers, which nothing here has. */
__asm__(".symver older_strtoul, strtoul@GLIBC_2.2.5");
extern unsigned long older_strtoul(const char *text, char **end, int base);

__attribute__((visibility("hidden"))) unsigned long __isoc23_strtoul(const char *text, char **end, int base)
{
    return older_strtoul(text, end, base);
}
