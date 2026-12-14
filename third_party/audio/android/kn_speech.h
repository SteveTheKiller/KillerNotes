#pragma once

#define KN_SPEECH __attribute__((visibility("default")))

#ifdef __cplusplus
extern "C" {
#endif

/* How much of the work is done, in percent. Returning 0 stops it. */
typedef int (*kn_speech_step)(int percent);

KN_SPEECH const char * kn_speech_version(void);

/* Takes the code for this processor into use. Once, before anything is opened. 0 when there is none. */
KN_SPEECH int kn_speech_load(void);

/* NULL when the model cannot be read. */
KN_SPEECH void * kn_speech_open(const char * model);

/* 16 kHz mono samples from -1 to 1. The language is a code such as "de", and "en" with an English model.
   0 is done, 1 is stopped by the step, and -1 is failed. */
KN_SPEECH int kn_speech_run(void * speech, const float * samples, int count, const char * language, int threads, kn_speech_step step);

/* What the last run heard, in UTF-8. */
KN_SPEECH int kn_speech_parts(void * speech);
KN_SPEECH const char * kn_speech_part(void * speech, int part);

KN_SPEECH void kn_speech_close(void * speech);

#ifdef __cplusplus
}
#endif
