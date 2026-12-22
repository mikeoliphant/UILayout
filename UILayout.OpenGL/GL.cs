using System;
using System.Runtime.InteropServices;
using System.Text;
using UILayout.Windowing;

namespace UILayout
{
    /// <summary>
    /// The OpenGL functions UILayout uses, of one context (on Windows their addresses can differ between contexts): the part
    /// of 3.3 core that OpenGL ES 3 has too. Named as OpenGL's, without the "gl".
    /// </summary>
    unsafe class GL
    {
        public const uint NO_ERROR = 0;
        public const uint TRIANGLES = 0x0004;
        public const uint ONE = 1, SRC_ALPHA = 0x0302, ONE_MINUS_SRC_ALPHA = 0x0303;
        public const uint CULL_FACE = 0x0B44, DEPTH_TEST = 0x0B71, BLEND = 0x0BE2, SCISSOR_TEST = 0x0C11;
        public const uint UNPACK_ROW_LENGTH = 0x0CF2, UNPACK_ALIGNMENT = 0x0CF5, PACK_ALIGNMENT = 0x0D05;
        public const uint TEXTURE_2D = 0x0DE1, TEXTURE0 = 0x84C0;
        public const uint UNSIGNED_BYTE = 0x1401, UNSIGNED_SHORT = 0x1403, FLOAT = 0x1406;
        public const uint RGBA = 0x1908, RGBA8 = 0x8058;
        public const uint VENDOR = 0x1F00, RENDERER = 0x1F01, VERSION = 0x1F02;
        public const uint NEAREST = 0x2600, LINEAR = 0x2601, LINEAR_MIPMAP_LINEAR = 0x2703;
        public const uint TEXTURE_MAG_FILTER = 0x2800, TEXTURE_MIN_FILTER = 0x2801, TEXTURE_WRAP_S = 0x2802, TEXTURE_WRAP_T = 0x2803;
        public const uint CLAMP_TO_EDGE = 0x812F, TEXTURE_MAX_LEVEL = 0x813D;
        public const uint TEXTURE_MAX_ANISOTROPY = 0x84FE, MAX_TEXTURE_MAX_ANISOTROPY = 0x84FF;
        public const uint COLOR_BUFFER_BIT = 0x4000;
        public const uint FRAMEBUFFER = 0x8D40, COLOR_ATTACHMENT0 = 0x8CE0;
        public const uint ARRAY_BUFFER = 0x8892, ELEMENT_ARRAY_BUFFER = 0x8893, STREAM_DRAW = 0x88E0, STATIC_DRAW = 0x88E4;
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
            GenVertexArrays = (delegate* unmanaged<int, uint*, void>)Load("GenVertexArrays");
            DeleteVertexArrays = (delegate* unmanaged<int, uint*, void>)Load("DeleteVertexArrays");
            BindVertexArray = (delegate* unmanaged<uint, void>)Load("BindVertexArray");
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

        /// <summary>Makes a program of a vertex and a fragment shader. The attributes get the locations 0, 1, ...</summary>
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

            fixed (byte* bytes = Encoding.UTF8.GetBytes(source + "\0")) shaderSource(shader, 1, &bytes, null);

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
