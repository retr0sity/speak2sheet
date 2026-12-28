using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Speak2Sheet
{
    /// <summary>
    /// Offline speech recognition with the transcribe.cpp library. The model stays loaded between
    /// recordings, so loading its file is only paid for once. Slow calls: keep them off the main thread.
    /// </summary>
    public sealed class SpeechEngine : IDisposable
    {
        // The structs below mirror transcribe.h of exactly this version.
        private const string LibraryVersion = "0.6.0";
        public const int SampleRate = 16000;

        private readonly object gate = new object();
        private readonly Library library;
        private IntPtr session;

        /// <param name="libraryFolder">Folder with the transcribe library and its ggml files.</param>
        /// <param name="threads">How many processor threads to use; 0 picks one per core.</param>
        public SpeechEngine(string libraryFolder, string modelPath, int threads = 0)
        {
            if (!File.Exists(modelPath)) throw new FileNotFoundException("Speech model not found", modelPath);
            library = Library.Load(libraryFolder);

            var load = new LoadParams();
            library.InitLoadParams(ref load);
            load.Backend = BackendCpu; // fast enough, and independent of graphics drivers
            var options = new SessionParams();
            library.InitSessionParams(ref options);
            options.Threads = threads > 0 ? threads : Math.Min(ProcessorCores.Count, 8);

            using (var path = new Utf8(modelPath))
                library.Check(library.Open(path.Pointer, ref load, ref options, out session));
        }

        /// <param name="samples">Mono audio at <see cref="SampleRate"/>.</param>
        /// <param name="language">Two-letter code such as "el" or "en".</param>
        public string Transcribe(float[] samples, string language)
        {
            lock (gate)
            {
                if (session == IntPtr.Zero) throw new ObjectDisposedException(nameof(SpeechEngine));
                using (var code = new Utf8(language))
                {
                    var run = new RunParams();
                    library.InitRunParams(ref run);
                    run.Language = code.Pointer;
                    library.Check(library.Run(session, samples, samples.Length, ref run));
                    return Utf8.Read(library.FullText(session)).Trim();
                }
            }
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (session == IntPtr.Zero) return;
                library.Close(session);
                session = IntPtr.Zero;
            }
        }

        private const int BackendCpu = 1;

        [StructLayout(LayoutKind.Sequential)]
        private struct LoadParams
        {
            public ulong Size;
            public int Backend;
            public IntPtr Device;
            [MarshalAs(UnmanagedType.U1)] public bool NoMemoryMap;
            [MarshalAs(UnmanagedType.U1)] public bool MetadataOnly;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SessionParams
        {
            public ulong Size;
            public int Threads, CacheType, ContextSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RunParams
        {
            public ulong Size;
            public int Task, Timestamps, Punctuation, NumberFormat, Diarize;
            public IntPtr Language, TargetLanguage;
            [MarshalAs(UnmanagedType.U1)] public bool KeepSpecialTags;
            public IntPtr Family;
            public int SpeculativeDrafts;
            public IntPtr Vocabulary;
            public int VocabularyCount;
            public IntPtr Prompt, Prefix;
            public int Style;
        }

        /// <summary>A null-terminated UTF-8 string for the library.</summary>
        private sealed class Utf8 : IDisposable
        {
            public readonly IntPtr Pointer;

            public Utf8(string text)
            {
                byte[] bytes = Encoding.UTF8.GetBytes(text + "\0");
                Pointer = Marshal.AllocHGlobal(bytes.Length);
                Marshal.Copy(bytes, 0, Pointer, bytes.Length);
            }

            public void Dispose() => Marshal.FreeHGlobal(Pointer);

            public static string Read(IntPtr text)
            {
                if (text == IntPtr.Zero) return "";
                int length = 0;
                while (Marshal.ReadByte(text, length) != 0) length++;
                var bytes = new byte[length];
                Marshal.Copy(text, bytes, 0, length);
                return Encoding.UTF8.GetString(bytes);
            }
        }

        /// <summary>
        /// Loaded by full path, because Unity does not look for libraries in StreamingAssets.
        /// Shared by all engines and never unloaded.
        /// </summary>
        private sealed class Library
        {
            private static readonly object LoadGate = new object();
            private static Library loaded;

            public readonly InitLoad InitLoadParams;
            public readonly InitSession InitSessionParams;
            public readonly InitRun InitRunParams;
            public readonly OpenSession Open;
            public readonly RunSession Run;
            public readonly GetText FullText;
            public readonly CloseSession Close;
            private readonly StatusText statusText;

            public static Library Load(string folder)
            {
                lock (LoadGate) return loaded ?? (loaded = new Library(folder));
            }

            private Library(string folder)
            {
                bool windows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
                string file = Path.GetFullPath(Path.Combine(folder, windows ? "transcribe.dll" : "libtranscribe.so"));
                IntPtr handle = windows
                    ? LoadLibraryEx(file, IntPtr.Zero, LoadFromItsOwnFolder)
                    : dlopen(file, ResolveNow);
                if (handle == IntPtr.Zero)
                    throw new DllNotFoundException($"Could not load {file} (error {Marshal.GetLastWin32Error()})");

                T Function<T>(string name)
                {
                    IntPtr address = windows ? GetProcAddress(handle, name) : dlsym(handle, name);
                    if (address == IntPtr.Zero) throw new EntryPointNotFoundException(name);
                    return Marshal.GetDelegateForFunctionPointer<T>(address);
                }

                string version = Utf8.Read(Function<Version>("transcribe_version")());
                if (version != LibraryVersion)
                    throw new NotSupportedException($"transcribe {version} found, {LibraryVersion} expected");

                statusText = Function<StatusText>("transcribe_status_string");
                InitLoadParams = Function<InitLoad>("transcribe_model_load_params_init");
                InitSessionParams = Function<InitSession>("transcribe_session_params_init");
                InitRunParams = Function<InitRun>("transcribe_run_params_init");
                Open = Function<OpenSession>("transcribe_open");
                Run = Function<RunSession>("transcribe_run");
                FullText = Function<GetText>("transcribe_full_text");
                Close = Function<CloseSession>("transcribe_close");

                using (var path = new Utf8(Path.GetFullPath(folder)))
                    Check(Function<InitBackends>("transcribe_init_backends")(path.Pointer));
            }

            public void Check(int status)
            {
                if (status != 0) throw new InvalidOperationException("Speech recognition: " + Utf8.Read(statusText(status)));
            }

            private const uint LoadFromItsOwnFolder = 0x1100; // LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR | _DEFAULT_DIRS
            private const int ResolveNow = 2;

            [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
            private static extern IntPtr LoadLibraryEx(string file, IntPtr reserved, uint flags);
            [DllImport("kernel32", CharSet = CharSet.Ansi)]
            private static extern IntPtr GetProcAddress(IntPtr library, string name);
            [DllImport("libdl.so.2")] private static extern IntPtr dlopen(string file, int flags);
            [DllImport("libdl.so.2")] private static extern IntPtr dlsym(IntPtr library, string name);
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr Version();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr StatusText(int status);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int InitBackends(IntPtr folder);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void InitLoad(ref LoadParams value);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void InitSession(ref SessionParams value);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void InitRun(ref RunParams value);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int OpenSession(IntPtr model, ref LoadParams load, ref SessionParams options, out IntPtr session);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int RunSession(IntPtr session, [In] float[] samples, int count, ref RunParams run);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr GetText(IntPtr session);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void CloseSession(IntPtr session);
    }
}
