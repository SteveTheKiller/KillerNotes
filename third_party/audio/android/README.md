# Speech engine for the Android app

whisper.cpp 1.9.5 (MIT), built from `../whisper.cpp-1.9.5.tar.gz`, with a small layer of our own on top.
whisper takes its settings as one large struct by value, which every kind of processor passes in another
way. `kn_speech.c` hides that behind a few plain functions, which `Engine/SpeechLibrary.cs` calls.

The libraries go into a folder for each ABI, here in this folder. The models are not part of the app. It
downloads the one that is chosen and checks its SHA-256 (`Engine/SpeechModels.cs`).

## Files

| File | SHA-256 |
|---|---|
| `arm64-v8a/libggml-base.so` | `0dd0d8fdbe99037a4be50d6d80b60f1776cd66467f7e6064161c2c3138b71c32` |
| `arm64-v8a/libggml-cpu-android_armv8.0_1.so` | `a7372e1583864b53c373902eace421384ed780b7a9c10d0632b4ad72746855df` |
| `arm64-v8a/libggml-cpu-android_armv8.2_1.so` | `2907f270f1208cc10b9be14258b05dd67468bc8b76e4017d769f329447c684ce` |
| `arm64-v8a/libggml-cpu-android_armv8.2_2.so` | `26a8f3ba2dd834a5eb65e92ea4532a11397260b7a611359ead0bc5aed6ee72c4` |
| `arm64-v8a/libggml-cpu-android_armv8.6_1.so` | `522841232f5f1af4690f68ed75e3e1b391aeba08e387f614a5647cb7a82d88db` |
| `arm64-v8a/libggml-cpu-android_armv9.0_1.so` | `9ba616e8a5b94eae795fcfaa0068d0ada6b27a92dd2766b27ad352820666786f` |
| `arm64-v8a/libggml-cpu-android_armv9.2_1.so` | `d58b2ab300bd4a38af38b8c367d8ec23d5a31db85eaa8045d9f0774f1cf53c3f` |
| `arm64-v8a/libggml-cpu-android_armv9.2_2.so` | `ff0ce8513253067d8b4e16673b029bac222ab84e6188eca016a41cdfdf00f053` |
| `arm64-v8a/libggml.so` | `d82b61e1db0edd66ae5a3daede223eecd9ffca89c5c5a362190b3ee60f54219d` |
| `arm64-v8a/libkn_speech.so` | `cf17012c566e5d1d61a9e2a18750b5e55722324da246d781441f9be0e6f6f16f` |
| `arm64-v8a/libwhisper.so` | `a1405c0f3ce10fd25711ff0392788970ce4151b7313cfa21abd8dad85b5297ef` |
| `x86_64/libkn_speech.so` | `7c517168a315a279e91574e03b166f7fe06a32423da07be8892fa249964e20bd` |

Phones differ a lot in what their processors can do, so on arm64 ggml is there once for each kind, and
`kn_speech_load` takes the best one that runs. The x86_64 library is for virtual phones and has everything
in one file.

## Building them again

`Build.ps1` needs the Android NDK (these were built with r29) and a folder with `cmake.exe` (3.22 or newer)
and `ninja.exe`. It writes the stripped libraries to `<Work>\out\<ABI>` and prints their hashes.

```powershell
.\Build.ps1 -Ndk C:\path\android-ndk-r29 -CMake C:\path\cmake\bin -Work C:\path\work
```

`-Abi armeabi-v7a` builds for 32-bit phones, which the app does not ship for. Keep its `-mfpu=neon-vfpv4`:
without it transcribing took about ten times as long on a 32-bit phone.
