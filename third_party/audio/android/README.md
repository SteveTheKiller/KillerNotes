# Speech engine for the Android app

whisper.cpp 1.9.5 (MIT), built from `../whisper.cpp-1.9.5.tar.gz`, with a small layer of our own on top.
whisper takes its settings as one large struct by value, which every kind of processor passes in another
way. `kn_speech.c` hides that behind a few plain functions, which `Engine/SpeechLibrary.cs` calls.

The libraries go into a folder for each ABI, here in this folder. The models are not part of the app. It
downloads the one that is chosen and checks its SHA-256 (`Engine/SpeechModels.cs`).

## Files

| File | SHA-256 |
|---|---|
| `arm64-v8a/libggml-base.so` | `ed7757fda27935476c820b23a571a5f71caff1ed854f237bf57c790d92a77e7d` |
| `arm64-v8a/libggml-cpu-android_armv8.0_1.so` | `1f44a9aeb9969aeb659619924572834335e08e99d1539e72500d3213c5f32344` |
| `arm64-v8a/libggml-cpu-android_armv8.2_1.so` | `673b41f4986dc058a9a9d06542e2766c68cab1c59f395776463f4cb0a3cf31b6` |
| `arm64-v8a/libggml-cpu-android_armv8.2_2.so` | `83495c0a683fcc07ed8a35adaec6434e8ef9581c4a2a518ae2fb56e8b65b34b0` |
| `arm64-v8a/libggml-cpu-android_armv8.6_1.so` | `e24d7314182cec55e47120e2db462da398f77680bba949ef6025d152b96fbe46` |
| `arm64-v8a/libggml-cpu-android_armv9.0_1.so` | `55d1890c1119103dc7258fd9386e1b6f87aebf747e27119dca39fd6dc29fc406` |
| `arm64-v8a/libggml-cpu-android_armv9.2_1.so` | `0e5b0d8b0f1345224679ade2c88c5c2adcaea570e70fb0b0b44c15726b098e2e` |
| `arm64-v8a/libggml-cpu-android_armv9.2_2.so` | `cb4e5de369071cc30207638914f86e5fe2f6febf7580ad4573312f06ffb25ef8` |
| `arm64-v8a/libggml.so` | `970e2dd43630aea2ff477b0718f7c92db7f7deebc0be022765b204e4390233bb` |
| `arm64-v8a/libkn_speech.so` | `c08de761c279d745e8b815d7a9d66a69441d1e8a445048a1b6a35172c9c0d039` |
| `arm64-v8a/libwhisper.so` | `fab56773dc278f20b40dfd5806bb0bcbb208a9f5286d6038ebfe659637e1cf45` |
| `x86_64/libkn_speech.so` | `a2bcce41e876039ec0d5f6a1a5959bed30d98f8e469beca0c78f3ea348b6930b` |

Phones differ a lot in what their processors can do, so on arm64 ggml is there once for each kind, and
`kn_speech_load` takes the best one that runs. The x86_64 library is for virtual phones and has everything
in one file.

## Building them again

`Build.ps1` needs the Android NDK (these were built with r29) and a folder with `cmake.exe` (3.22 or newer)
and `ninja.exe`. It writes the stripped libraries to `<Work>\out\<ABI>` and prints their hashes. whisper's
error messages say `/_/` for the folders of the computer that built it, and the script stops when a library
still names one. No folder it is given can have a space in its name.

```powershell
.\Build.ps1 -Ndk C:\path\android-ndk-r29 -CMake C:\path\cmake\bin -Work C:\path\work
```

`-Abi armeabi-v7a` builds for 32-bit phones, which the app does not ship for. Keep its `-mfpu=neon-vfpv4`:
without it transcribing took about ten times as long on a 32-bit phone.
