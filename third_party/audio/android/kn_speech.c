/* What the app asks of whisper.cpp. whisper takes its settings as one large struct by value, which each
   kind of processor passes in another way, so only code built for that processor can call it. */
#include "kn_speech.h"
#include "ggml-backend.h"
#include "whisper.h"
#include <stdbool.h>
#include <stddef.h>

struct work { kn_speech_step step; int percent, stopped; };

static void progress(struct whisper_context * c, struct whisper_state * s, int percent, void * data) {
    (void) c; (void) s;
    ((struct work *) data)->percent = percent;
}

static bool stops(void * data) {
    struct work * w = data;
    if (!w->stopped && w->step != NULL && w->step(w->percent) == 0) w->stopped = 1;
    return w->stopped != 0;
}

const char * kn_speech_version(void) { return whisper_version(); }

#ifdef KN_SPEECH_VARIANTS
#include <dlfcn.h>

/* ggml looks for its builds in a folder, but Android can leave an app's libraries inside the APK, where
   there is none. By name they are found either way. Each says how well it suits the processor, and 0 is
   not at all. */
int kn_speech_load(void) {
    static const char * const builds[] = { KN_SPEECH_VARIANTS };
    const char * best = NULL;
    int most = 0;
    for (size_t i = 0; i < sizeof builds / sizeof *builds; i++) {
        void * build = dlopen(builds[i], RTLD_NOW | RTLD_LOCAL);
        if (build == NULL) continue;
        int (*score)(void) = (int (*)(void)) dlsym(build, "ggml_backend_score");
        int now = score != NULL ? score() : 0;
        if (now > most) { most = now; best = builds[i]; }
        dlclose(build);
    }
    return best != NULL && ggml_backend_load(best) != NULL;
}
#else
int kn_speech_load(void) { return 1; }
#endif

void * kn_speech_open(const char * model) {
    struct whisper_context_params p = whisper_context_default_params();
    p.use_gpu = false;
    return whisper_init_from_file_with_params(model, p);
}

int kn_speech_run(void * speech, const float * samples, int count, const char * language, int threads, kn_speech_step step) {
    struct work w = { step, 0, 0 };
    struct whisper_full_params p = whisper_full_default_params(WHISPER_SAMPLING_GREEDY);
    p.language = language;
    p.n_threads = threads;
    p.print_special = p.print_progress = p.print_realtime = p.print_timestamps = false;
    p.progress_callback = progress;
    p.progress_callback_user_data = &w;
    p.abort_callback = stops;
    p.abort_callback_user_data = &w;
    int result = whisper_full(speech, p, samples, count);
    return w.stopped ? 1 : result == 0 ? 0 : -1;
}

int kn_speech_parts(void * speech) { return whisper_full_n_segments(speech); }
const char * kn_speech_part(void * speech, int part) { return whisper_full_get_segment_text(speech, part); }
void kn_speech_close(void * speech) { whisper_free(speech); }
