using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using UILayout.Windowing;

namespace UILayout
{
    /// <summary>
    /// OpenGL's functions, of one context (on Windows their addresses can differ between contexts): the ones UILayout uses, and
    /// more for an app's own drawing. All are in both OpenGL 3.3 core and OpenGL ES 3; those that OpenGL ES 2 doesn't have are null
    /// there (<see cref="IsES2"/>): vertex arrays, instancing, integer attributes and BlitFramebuffer. Named as OpenGL's, without the "gl". For
    /// others, see <see cref="GLContext.GetProcAddress"/> (<see cref="GpuDevice.Context"/>).
    /// </summary>
    public unsafe class GL
    {
        public const uint NO_ERROR = 0;
        public const uint POINTS = 0x0000, LINES = 0x0001, LINE_LOOP = 0x0002, LINE_STRIP = 0x0003;
        public const uint TRIANGLES = 0x0004, TRIANGLE_STRIP = 0x0005, TRIANGLE_FAN = 0x0006;
        public const uint ZERO = 0, ONE = 1, SRC_COLOR = 0x0300, ONE_MINUS_SRC_COLOR = 0x0301, SRC_ALPHA = 0x0302, ONE_MINUS_SRC_ALPHA = 0x0303;
        public const uint DST_ALPHA = 0x0304, ONE_MINUS_DST_ALPHA = 0x0305, DST_COLOR = 0x0306, ONE_MINUS_DST_COLOR = 0x0307;
        public const uint FUNC_ADD = 0x8006, MIN = 0x8007, MAX = 0x8008, FUNC_SUBTRACT = 0x800A, FUNC_REVERSE_SUBTRACT = 0x800B;
        public const uint NEVER = 0x0200, LESS = 0x0201, EQUAL = 0x0202, LEQUAL = 0x0203, GREATER = 0x0204, NOTEQUAL = 0x0205, GEQUAL = 0x0206, ALWAYS = 0x0207;
        public const uint FRONT = 0x0404, BACK = 0x0405, FRONT_AND_BACK = 0x0408, CW = 0x0900, CCW = 0x0901;
        public const uint STENCIL_TEST = 0x0B90, KEEP = 0x1E00, REPLACE = 0x1E01, INCR = 0x1E02, DECR = 0x1E03, INVERT = 0x150A;
        public const uint CULL_FACE = 0x0B44, DEPTH_TEST = 0x0B71, BLEND = 0x0BE2, SCISSOR_TEST = 0x0C11;
        public const uint UNPACK_ROW_LENGTH = 0x0CF2, UNPACK_ALIGNMENT = 0x0CF5, PACK_ALIGNMENT = 0x0D05;
        public const uint TEXTURE_2D = 0x0DE1, TEXTURE0 = 0x84C0;
        public const uint UNSIGNED_BYTE = 0x1401, UNSIGNED_SHORT = 0x1403, FLOAT = 0x1406;
        public const uint RGBA = 0x1908, RGBA8 = 0x8058;
        public const uint VENDOR = 0x1F00, RENDERER = 0x1F01, VERSION = 0x1F02, EXTENSIONS = 0x1F03;
        public const uint NEAREST = 0x2600, LINEAR = 0x2601, NEAREST_MIPMAP_NEAREST = 0x2700, LINEAR_MIPMAP_LINEAR = 0x2703;
        public const uint TEXTURE_MAG_FILTER = 0x2800, TEXTURE_MIN_FILTER = 0x2801, TEXTURE_WRAP_S = 0x2802, TEXTURE_WRAP_T = 0x2803;
        public const uint CLAMP_TO_EDGE = 0x812F, TEXTURE_MAX_LEVEL = 0x813D;
        public const uint TEXTURE_MAX_ANISOTROPY = 0x84FE, MAX_TEXTURE_MAX_ANISOTROPY = 0x84FF;
        public const uint REPEAT = 0x2901, MIRRORED_REPEAT = 0x8370;
        public const uint DEPTH_BUFFER_BIT = 0x0100, STENCIL_BUFFER_BIT = 0x0400, COLOR_BUFFER_BIT = 0x4000;
        public const uint FRAMEBUFFER = 0x8D40, READ_FRAMEBUFFER = 0x8CA8, DRAW_FRAMEBUFFER = 0x8CA9, RENDERBUFFER = 0x8D41;
        public const uint COLOR_ATTACHMENT0 = 0x8CE0, DEPTH_ATTACHMENT = 0x8D00, STENCIL_ATTACHMENT = 0x8D20, DEPTH_STENCIL_ATTACHMENT = 0x821A;
        public const uint DEPTH24_STENCIL8 = 0x88F0, DEPTH_COMPONENT16 = 0x81A5, DEPTH_COMPONENT24 = 0x81A6, FRAMEBUFFER_COMPLETE = 0x8CD5;
        public const uint FRAMEBUFFER_BINDING = 0x8CA6, VIEWPORT = 0x0BA2, SCISSOR_BOX = 0x0C10;
        public const uint ARRAY_BUFFER = 0x8892, ELEMENT_ARRAY_BUFFER = 0x8893, STREAM_DRAW = 0x88E0, STATIC_DRAW = 0x88E4, DYNAMIC_DRAW = 0x88E8;
        public const uint FRAGMENT_SHADER = 0x8B30, VERTEX_SHADER = 0x8B31, COMPILE_STATUS = 0x8B81, LINK_STATUS = 0x8B82;

        public readonly delegate* unmanaged<uint> GetError;
        public readonly delegate* unmanaged<uint, void> Enable, Disable, Clear, ActiveTexture, BindVertexArray, EnableVertexAttribArray,
            CompileShader, DeleteShader, LinkProgram, UseProgram, DeleteProgram;
        public readonly delegate* unmanaged<uint, uint, void> BlendFunc, BindTexture, BindBuffer, BindFramebuffer, AttachShader;
        public readonly delegate* unmanaged<int, int, int, int, void> Viewport, Scissor;
        public readonly delegate* unmanaged<float, float, float, float, void> ClearColor;
        public readonly delegate* unmanaged<int, uint*, void> GenTextures, DeleteTextures, GenBuffers, DeleteBuffers, GenVertexArrays,
            DeleteVertexArrays, GenFramebuffers, DeleteFramebuffers;
        public readonly delegate* unmanaged<uint, uint, uint, uint, int, void> FramebufferTexture2D;
        public readonly delegate* unmanaged<uint, int, int, int, int, int, uint, uint, void*, void> TexImage2D;
        public readonly delegate* unmanaged<uint, int, int, int, int, int, uint, uint, void*, void> TexSubImage2D;
        public readonly delegate* unmanaged<uint, uint, int, void> TexParameteri;
        public readonly delegate* unmanaged<uint, int, void> PixelStorei;
        public readonly delegate* unmanaged<uint, int*, void> GetIntegerv;
        public readonly delegate* unmanaged<int, int, int, int, uint, uint, void*, void> ReadPixels;
        public readonly delegate* unmanaged<uint, nint, void*, uint, void> BufferData;
        public readonly delegate* unmanaged<uint, nint, nint, void*, void> BufferSubData;
        public readonly delegate* unmanaged<uint, int, uint, byte, int, void*, void> VertexAttribPointer;
        public readonly delegate* unmanaged<uint, int, uint, void*, void> DrawElements;
        public readonly delegate* unmanaged<int, int, void> Uniform1i;
        public readonly delegate* unmanaged<int, int, byte, float*, void> UniformMatrix4fv;

        // Not used by UILayout: for an app's own drawing
        public readonly delegate* unmanaged<uint, int, int, void> DrawArrays;
        public readonly delegate* unmanaged<uint, int, int, int, void> DrawArraysInstanced;
        public readonly delegate* unmanaged<uint, int, uint, void*, int, void> DrawElementsInstanced;
        public readonly delegate* unmanaged<uint, void> DisableVertexAttribArray, GenerateMipmap, BlendEquation, DepthFunc,
            CullFace, FrontFace, StencilMask;
        public readonly delegate* unmanaged<uint, uint, void> VertexAttribDivisor, BlendEquationSeparate, BindRenderbuffer;
        public readonly delegate* unmanaged<uint, int, uint, int, void*, void> VertexAttribIPointer;
        public readonly delegate* unmanaged<uint, uint, uint, uint, void> BlendFuncSeparate, FramebufferRenderbuffer;
        public readonly delegate* unmanaged<float, float, float, float, void> BlendColor;
        public readonly delegate* unmanaged<byte, byte, byte, byte, void> ColorMask;
        public readonly delegate* unmanaged<byte, void> DepthMask;
        public readonly delegate* unmanaged<uint, int, uint, void> StencilFunc;
        public readonly delegate* unmanaged<uint, uint, uint, void> StencilOp;
        public readonly delegate* unmanaged<int, void> ClearStencil;
        public readonly delegate* unmanaged<uint, uint> CheckFramebufferStatus;
        public readonly delegate* unmanaged<int, uint*, void> GenRenderbuffers, DeleteRenderbuffers;
        public readonly delegate* unmanaged<uint, uint, int, int, void> RenderbufferStorage;
        public readonly delegate* unmanaged<int, int, int, int, int, int, int, int, uint, uint, void> BlitFramebuffer;
        public readonly delegate* unmanaged<int, float, void> Uniform1f;
        public readonly delegate* unmanaged<int, float, float, void> Uniform2f;
        public readonly delegate* unmanaged<int, float, float, float, void> Uniform3f;
        public readonly delegate* unmanaged<int, float, float, float, float, void> Uniform4f;
        public readonly delegate* unmanaged<int, int, int, void> Uniform2i;
        public readonly delegate* unmanaged<int, int, int, int, void> Uniform3i;
        public readonly delegate* unmanaged<int, int, int, int, int, void> Uniform4i;
        public readonly delegate* unmanaged<int, int, float*, void> Uniform1fv, Uniform2fv, Uniform3fv, Uniform4fv;
        public readonly delegate* unmanaged<int, int, int*, void> Uniform1iv;
        public readonly delegate* unmanaged<int, int, byte, float*, void> UniformMatrix2fv, UniformMatrix3fv;

        readonly delegate* unmanaged<uint, byte*> getString;
        readonly delegate* unmanaged<uint, uint> createShader;
        readonly delegate* unmanaged<uint> createProgram;
        readonly delegate* unmanaged<uint, int, byte**, int*, void> shaderSource;
        readonly delegate* unmanaged<uint, uint, int*, void> getShaderiv, getProgramiv;
        readonly delegate* unmanaged<uint, int, int*, byte*, void> getShaderInfoLog, getProgramInfoLog;
        readonly delegate* unmanaged<uint, uint, byte*, void> bindAttribLocation;
        readonly delegate* unmanaged<uint, byte*, int> getUniformLocation;

        /// <summary>Loads the functions. The context must be current.</summary>
        public GL(GLContext context)
        {
            void* Load(string name)
            {
                nint address = context.GetProcAddress("gl" + name);

                if (address == 0) throw new InvalidOperationException("OpenGL has no gl" + name);

                return (void*)address;
            }

            getString = (delegate* unmanaged<uint, byte*>)Load("GetString");

            string version = GetString(VERSION);

            IsES = version.StartsWith("OpenGL ES", StringComparison.Ordinal);
            IsES2 = version.StartsWith("OpenGL ES 2", StringComparison.Ordinal);

            // What OpenGL ES 2 doesn't have. Android can have an address for it there too, of a function that does nothing.
            void* LoadES3(string name) => IsES2 ? null : Load(name);

            GetError = (delegate* unmanaged<uint>)Load("GetError");
            Enable = (delegate* unmanaged<uint, void>)Load("Enable");
            Disable = (delegate* unmanaged<uint, void>)Load("Disable");
            BlendFunc = (delegate* unmanaged<uint, uint, void>)Load("BlendFunc");
            Viewport = (delegate* unmanaged<int, int, int, int, void>)Load("Viewport");
            Scissor = (delegate* unmanaged<int, int, int, int, void>)Load("Scissor");
            ClearColor = (delegate* unmanaged<float, float, float, float, void>)Load("ClearColor");
            Clear = (delegate* unmanaged<uint, void>)Load("Clear");
            ReadPixels = (delegate* unmanaged<int, int, int, int, uint, uint, void*, void>)Load("ReadPixels");

            GenTextures = (delegate* unmanaged<int, uint*, void>)Load("GenTextures");
            DeleteTextures = (delegate* unmanaged<int, uint*, void>)Load("DeleteTextures");
            ActiveTexture = (delegate* unmanaged<uint, void>)Load("ActiveTexture");
            BindTexture = (delegate* unmanaged<uint, uint, void>)Load("BindTexture");
            TexImage2D = (delegate* unmanaged<uint, int, int, int, int, int, uint, uint, void*, void>)Load("TexImage2D");
            TexSubImage2D = (delegate* unmanaged<uint, int, int, int, int, int, uint, uint, void*, void>)Load("TexSubImage2D");
            TexParameteri = (delegate* unmanaged<uint, uint, int, void>)Load("TexParameteri");
            PixelStorei = (delegate* unmanaged<uint, int, void>)Load("PixelStorei");
            GetIntegerv = (delegate* unmanaged<uint, int*, void>)Load("GetIntegerv");

            GenFramebuffers = (delegate* unmanaged<int, uint*, void>)Load("GenFramebuffers");
            DeleteFramebuffers = (delegate* unmanaged<int, uint*, void>)Load("DeleteFramebuffers");
            BindFramebuffer = (delegate* unmanaged<uint, uint, void>)Load("BindFramebuffer");
            FramebufferTexture2D = (delegate* unmanaged<uint, uint, uint, uint, int, void>)Load("FramebufferTexture2D");

            GenBuffers = (delegate* unmanaged<int, uint*, void>)Load("GenBuffers");
            DeleteBuffers = (delegate* unmanaged<int, uint*, void>)Load("DeleteBuffers");
            BindBuffer = (delegate* unmanaged<uint, uint, void>)Load("BindBuffer");
            BufferData = (delegate* unmanaged<uint, nint, void*, uint, void>)Load("BufferData");
            BufferSubData = (delegate* unmanaged<uint, nint, nint, void*, void>)Load("BufferSubData");
            GenVertexArrays = (delegate* unmanaged<int, uint*, void>)LoadES3("GenVertexArrays");
            DeleteVertexArrays = (delegate* unmanaged<int, uint*, void>)LoadES3("DeleteVertexArrays");
            BindVertexArray = (delegate* unmanaged<uint, void>)LoadES3("BindVertexArray");
            EnableVertexAttribArray = (delegate* unmanaged<uint, void>)Load("EnableVertexAttribArray");
            VertexAttribPointer = (delegate* unmanaged<uint, int, uint, byte, int, void*, void>)Load("VertexAttribPointer");
            DrawElements = (delegate* unmanaged<uint, int, uint, void*, void>)Load("DrawElements");

            createShader = (delegate* unmanaged<uint, uint>)Load("CreateShader");
            shaderSource = (delegate* unmanaged<uint, int, byte**, int*, void>)Load("ShaderSource");
            CompileShader = (delegate* unmanaged<uint, void>)Load("CompileShader");
            getShaderiv = (delegate* unmanaged<uint, uint, int*, void>)Load("GetShaderiv");
            getShaderInfoLog = (delegate* unmanaged<uint, int, int*, byte*, void>)Load("GetShaderInfoLog");
            DeleteShader = (delegate* unmanaged<uint, void>)Load("DeleteShader");
            createProgram = (delegate* unmanaged<uint>)Load("CreateProgram");
            AttachShader = (delegate* unmanaged<uint, uint, void>)Load("AttachShader");
            bindAttribLocation = (delegate* unmanaged<uint, uint, byte*, void>)Load("BindAttribLocation");
            LinkProgram = (delegate* unmanaged<uint, void>)Load("LinkProgram");
            getProgramiv = (delegate* unmanaged<uint, uint, int*, void>)Load("GetProgramiv");
            getProgramInfoLog = (delegate* unmanaged<uint, int, int*, byte*, void>)Load("GetProgramInfoLog");
            UseProgram = (delegate* unmanaged<uint, void>)Load("UseProgram");
            DeleteProgram = (delegate* unmanaged<uint, void>)Load("DeleteProgram");
            getUniformLocation = (delegate* unmanaged<uint, byte*, int>)Load("GetUniformLocation");
            Uniform1i = (delegate* unmanaged<int, int, void>)Load("Uniform1i");
            UniformMatrix4fv = (delegate* unmanaged<int, int, byte, float*, void>)Load("UniformMatrix4fv");

            // For an app's own drawing
            DrawArrays = (delegate* unmanaged<uint, int, int, void>)Load("DrawArrays");
            DrawArraysInstanced = (delegate* unmanaged<uint, int, int, int, void>)LoadES3("DrawArraysInstanced");
            DrawElementsInstanced = (delegate* unmanaged<uint, int, uint, void*, int, void>)LoadES3("DrawElementsInstanced");
            DisableVertexAttribArray = (delegate* unmanaged<uint, void>)Load("DisableVertexAttribArray");
            GenerateMipmap = (delegate* unmanaged<uint, void>)Load("GenerateMipmap");
            BlendEquation = (delegate* unmanaged<uint, void>)Load("BlendEquation");
            DepthFunc = (delegate* unmanaged<uint, void>)Load("DepthFunc");
            CullFace = (delegate* unmanaged<uint, void>)Load("CullFace");
            FrontFace = (delegate* unmanaged<uint, void>)Load("FrontFace");
            StencilMask = (delegate* unmanaged<uint, void>)Load("StencilMask");
            VertexAttribDivisor = (delegate* unmanaged<uint, uint, void>)LoadES3("VertexAttribDivisor");
            BlendEquationSeparate = (delegate* unmanaged<uint, uint, void>)Load("BlendEquationSeparate");
            BindRenderbuffer = (delegate* unmanaged<uint, uint, void>)Load("BindRenderbuffer");
            VertexAttribIPointer = (delegate* unmanaged<uint, int, uint, int, void*, void>)LoadES3("VertexAttribIPointer");
            BlendFuncSeparate = (delegate* unmanaged<uint, uint, uint, uint, void>)Load("BlendFuncSeparate");
            FramebufferRenderbuffer = (delegate* unmanaged<uint, uint, uint, uint, void>)Load("FramebufferRenderbuffer");
            BlendColor = (delegate* unmanaged<float, float, float, float, void>)Load("BlendColor");
            ColorMask = (delegate* unmanaged<byte, byte, byte, byte, void>)Load("ColorMask");
            DepthMask = (delegate* unmanaged<byte, void>)Load("DepthMask");
            StencilFunc = (delegate* unmanaged<uint, int, uint, void>)Load("StencilFunc");
            StencilOp = (delegate* unmanaged<uint, uint, uint, void>)Load("StencilOp");
            ClearStencil = (delegate* unmanaged<int, void>)Load("ClearStencil");
            CheckFramebufferStatus = (delegate* unmanaged<uint, uint>)Load("CheckFramebufferStatus");
            GenRenderbuffers = (delegate* unmanaged<int, uint*, void>)Load("GenRenderbuffers");
            DeleteRenderbuffers = (delegate* unmanaged<int, uint*, void>)Load("DeleteRenderbuffers");
            RenderbufferStorage = (delegate* unmanaged<uint, uint, int, int, void>)Load("RenderbufferStorage");
            BlitFramebuffer = (delegate* unmanaged<int, int, int, int, int, int, int, int, uint, uint, void>)LoadES3("BlitFramebuffer");
            Uniform1f = (delegate* unmanaged<int, float, void>)Load("Uniform1f");
            Uniform2f = (delegate* unmanaged<int, float, float, void>)Load("Uniform2f");
            Uniform3f = (delegate* unmanaged<int, float, float, float, void>)Load("Uniform3f");
            Uniform4f = (delegate* unmanaged<int, float, float, float, float, void>)Load("Uniform4f");
            Uniform2i = (delegate* unmanaged<int, int, int, void>)Load("Uniform2i");
            Uniform3i = (delegate* unmanaged<int, int, int, int, void>)Load("Uniform3i");
            Uniform4i = (delegate* unmanaged<int, int, int, int, int, void>)Load("Uniform4i");
            Uniform1fv = (delegate* unmanaged<int, int, float*, void>)Load("Uniform1fv");
            Uniform2fv = (delegate* unmanaged<int, int, float*, void>)Load("Uniform2fv");
            Uniform3fv = (delegate* unmanaged<int, int, float*, void>)Load("Uniform3fv");
            Uniform4fv = (delegate* unmanaged<int, int, float*, void>)Load("Uniform4fv");
            Uniform1iv = (delegate* unmanaged<int, int, int*, void>)Load("Uniform1iv");
            UniformMatrix2fv = (delegate* unmanaged<int, int, byte, float*, void>)Load("UniformMatrix2fv");
            UniformMatrix3fv = (delegate* unmanaged<int, int, byte, float*, void>)Load("UniformMatrix3fv");
        }

        /// <summary>Whether this is OpenGL ES (Android).</summary>
        public bool IsES { get; }

        /// <summary>Whether this is OpenGL ES 2, on Android devices without OpenGL ES 3: older ones, and cheap TVs. It lacks some of
        /// the functions, and of what the others can do (a texture's largest level, for example).</summary>
        public bool IsES2 { get; }

        /// <summary>Whether the context has an extension, such as "GL_OES_texture_npot". Only for OpenGL ES.</summary>
        internal bool HasExtension(string name) => Array.IndexOf(GetString(EXTENSIONS).Split(' '), name) >= 0;

        // What a shader starts with: the language's version, and in ES the precision, which has no default for a fragment
        // shader's floats. Those of ES 2 needn't have high precision.
        string ShaderHeader => IsES2 ? "#version 100\n#ifdef GL_FRAGMENT_PRECISION_HIGH\nprecision highp float;\n#else\nprecision mediump float;\n#endif\n" :
            IsES ? "#version 300 es\nprecision highp float;\nprecision mediump sampler2D;\n" : "#version 330 core\n";

        // A shader in the language of ES 2, which has other names for what goes in and out, one output with a fixed name, and
        // texture2D
        static string ToES2(uint type, string source)
        {
            source = Regex.Replace(source, @"^([ \t]*)in\s", (type == VERTEX_SHADER) ? "$1attribute " : "$1varying ", RegexOptions.Multiline);

            if (type == VERTEX_SHADER)
            {
                source = Regex.Replace(source, @"^([ \t]*)out\s", "$1varying ", RegexOptions.Multiline);
            }
            else
            {
                Match output = Regex.Match(source, @"^[ \t]*out\s+vec4\s+(\w+)\s*;", RegexOptions.Multiline);

                if (output.Success)
                    source = Regex.Replace(source.Remove(output.Index, output.Length), $@"\b{output.Groups[1].Value}\b", "gl_FragColor");
            }

            return Regex.Replace(source, @"\btexture\s*\(", "texture2D(");
        }

        /// <summary>The most a texture's anisotropy can be: 1 where it isn't supported (an extension before OpenGL 4.6, though
        /// nearly everywhere).</summary>
        public int GetMaxAnisotropy()
        {
            int most = 1;

            GetIntegerv(MAX_TEXTURE_MAX_ANISOTROPY, &most);

            // Unsupported: an error, which isn't the next check's
            return (GetError() == NO_ERROR) ? Math.Max(most, 1) : 1;
        }

        public string GetString(uint name) => Marshal.PtrToStringUTF8((IntPtr)getString(name)) ?? "";

        /// <summary>Throws if an OpenGL call since the last check failed.</summary>
        public void Check(string what)
        {
            uint error = GetError();

            if (error != NO_ERROR) throw new InvalidOperationException($"OpenGL error 0x{error:x} ({what})");
        }

        /// <summary>
        /// Makes a program of a vertex and a fragment shader, given without a #version line: they get the one for this
        /// OpenGL. The attributes get the locations 0, 1, ... For OpenGL ES 2, shaders in the others' language are rewritten:
        /// simple ones only, with each "in" and "out" at the start of a line, and one output.
        /// </summary>
        public uint CreateProgram(string vertexSource, string fragmentSource, params string[] attributes)
        {
            uint vertex = Compile(VERTEX_SHADER, vertexSource), fragment = Compile(FRAGMENT_SHADER, fragmentSource);
            uint program = createProgram();

            AttachShader(program, vertex);
            AttachShader(program, fragment);

            for (int i = 0; i < attributes.Length; i++)
            {
                fixed (byte* name = Encoding.UTF8.GetBytes(attributes[i] + "\0")) bindAttribLocation(program, (uint)i, name);
            }

            LinkProgram(program);

            // They stay as long as the program does
            DeleteShader(vertex);
            DeleteShader(fragment);

            int linked;

            getProgramiv(program, LINK_STATUS, &linked);

            if (linked == 0)
            {
                byte* log = stackalloc byte[2048];

                getProgramInfoLog(program, 2048, null, log);

                throw new InvalidOperationException("OpenGL shaders can't be linked: " + Marshal.PtrToStringUTF8((IntPtr)log));
            }

            return program;
        }

        public int GetUniformLocation(uint program, string name)
        {
            fixed (byte* bytes = Encoding.UTF8.GetBytes(name + "\0")) return getUniformLocation(program, bytes);
        }

        uint Compile(uint type, string source)
        {
            uint shader = createShader(type);

            if (IsES2) source = ToES2(type, source);

            fixed (byte* bytes = Encoding.UTF8.GetBytes(ShaderHeader + source + "\0")) shaderSource(shader, 1, &bytes, null);

            CompileShader(shader);

            int compiled;

            getShaderiv(shader, COMPILE_STATUS, &compiled);

            if (compiled == 0)
            {
                byte* log = stackalloc byte[2048];

                getShaderInfoLog(shader, 2048, null, log);

                throw new InvalidOperationException("OpenGL shader can't be compiled: " + Marshal.PtrToStringUTF8((IntPtr)log));
            }

            return shader;
        }
    }
}
