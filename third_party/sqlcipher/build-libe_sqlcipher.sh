#!/bin/sh
# Builds libe_sqlcipher.so (Linux x64) from the same sources, crypto provider and
# defines as build-e_sqlcipher.sh, minus its Windows ones, so a notepad written on
# either system opens on the other. Run it in the folder that holds the extracted
# tarballs, after the amalgamation step in README.md.
#
# glibc-compat.h keeps the library loading on distributions older than the build host.
set -e
HERE=$(cd "$(dirname "$0")" && pwd)
SC=./sqlcipher-4.22.0
LTC=./libtomcrypt-1.18.2/src

LTC_FILES="
modes/cbc/cbc_decrypt.c modes/cbc/cbc_done.c modes/cbc/cbc_encrypt.c
modes/cbc/cbc_getiv.c modes/cbc/cbc_setiv.c modes/cbc/cbc_start.c
prngs/fortuna.c prngs/rng_get_bytes.c
mac/hmac/hmac_done.c mac/hmac/hmac_file.c mac/hmac/hmac_init.c
mac/hmac/hmac_memory.c mac/hmac/hmac_memory_multi.c mac/hmac/hmac_process.c
hashes/sha2/sha256.c hashes/sha2/sha512.c hashes/sha1.c
hashes/helper/hash_memory.c
ciphers/aes/aes.c
misc/crypt/crypt_argchk.c misc/crypt/crypt_hash_is_valid.c
misc/crypt/crypt_hash_descriptor.c misc/crypt/crypt_cipher_descriptor.c
misc/crypt/crypt_cipher_is_valid.c misc/crypt/crypt_find_cipher.c
misc/crypt/crypt_register_hash.c misc/crypt/crypt_register_cipher.c
misc/crypt/crypt_find_hash.c misc/crypt/crypt_register_prng.c
misc/crypt/crypt_prng_descriptor.c
misc/zeromem.c misc/compare_testvector.c misc/pkcs5/pkcs_5_2.c
"
SRCS="$SC/sqlite3.c"
for f in $LTC_FILES; do SRCS="$SRCS $LTC/$f"; done

gcc -std=gnu17 -shared -fPIC -O2 -fvisibility=hidden -include "$HERE/glibc-compat.h" \
  -o libe_sqlcipher.so $SRCS \
  -I$SC -I$LTC/headers \
  -DLTC_NO_PROTOTYPES -DLTC_SOURCE \
  -DSQLITE_HAS_CODEC -DSQLITE_TEMP_STORE=2 \
  -DSQLCIPHER_CRYPTO_LIBTOMCRYPT '-DCIPHER="AES-256-CBC"' \
  -DSQLITE_ENABLE_COLUMN_METADATA -DSQLITE_ENABLE_FTS3_PARENTHESIS \
  -DSQLITE_ENABLE_FTS4 -DSQLITE_ENABLE_FTS5 -DSQLITE_ENABLE_JSON1 \
  -DSQLITE_ENABLE_MATH_FUNCTIONS -DSQLITE_ENABLE_RTREE \
  -DSQLITE_ENABLE_SNAPSHOT -DSQLITE_DEFAULT_FOREIGN_KEYS=1 \
  -DSQLITE_OS_UNIX=1 -DHAVE_USLEEP=1 \
  '-DSQLITE_API=__attribute__((visibility("default")))' \
  -DSQLITE_EXTRA_INIT=sqlcipher_extra_init -DSQLITE_EXTRA_INIT_MUTEXED=sqlcipher_extra_init \
  -DSQLITE_EXTRA_SHUTDOWN=sqlcipher_extra_shutdown \
  -Wl,-Bsymbolic -Wl,-z,relro,-z,now -Wl,-z,noexecstack -lm -lpthread -ldl
strip --strip-unneeded libe_sqlcipher.so
