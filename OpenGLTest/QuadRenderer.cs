using System;
using System.Numerics;
using System.Runtime.InteropServices;
using UILayout.Windowing;

namespace UILayout
{
    /// <summary>
    /// Draws one textured quad over a window: a 2x2 texture whose texels fill the quarters, in the order red, green / blue,
    /// white, all multiplied by a tint. The projection has its origin at the top left, as UILayout's.
    /// </summary>
    unsafe class QuadRenderer : IDisposable
    {
        const string VertexShader = """
            #version 330 core
            in vec2 position;
            in vec2 texturePosition;
            in vec4 color;
            uniform mat4 projection;
            out vec2 uv;
            out vec4 tint;
            void main()
            {
                gl_Position = projection * vec4(position, 0.0, 1.0);
                uv = texturePosition;
                tint = color;
            }
            """;

        const string FragmentShader = """
            #version 330 core
            in vec2 uv;
            in vec4 tint;
            uniform sampler2D image;
            out vec4 result;
            void main()
            {
                result = texture(image, uv) * tint;
            }
            """;

        [StructLayout(LayoutKind.Sequential)]
        struct Vertex
        {
            public Vector2 Position, TexturePosition;
            public uint Color;
        }

        readonly GLContext context;
        readonly GL gl;
        readonly uint program, vertexArray, vertexBuffer, indexBuffer, texture;
        readonly int projection;
        readonly uint tint;

        public QuadRenderer(NativeWindowType type, nint window, uint tint)
        {
            this.tint = tint;

            context = GLContext.Create(type, window);
            context.MakeCurrent();

            gl = new GL(context);

            program = gl.CreateProgram(VertexShader, FragmentShader, "position", "texturePosition", "color");
            projection = gl.GetUniformLocation(program, "projection");

            uint name;

            gl.GenVertexArrays(1, &name);
            vertexArray = name;
            gl.BindVertexArray(vertexArray);

            gl.GenBuffers(1, &name);
            vertexBuffer = name;
            gl.BindBuffer(GL.ARRAY_BUFFER, vertexBuffer);

            gl.EnableVertexAttribArray(0);
            gl.EnableVertexAttribArray(1);
            gl.EnableVertexAttribArray(2);
            gl.VertexAttribPointer(0, 2, GL.FLOAT, 0, sizeof(Vertex), (void*)0);
            gl.VertexAttribPointer(1, 2, GL.FLOAT, 0, sizeof(Vertex), (void*)8);
            gl.VertexAttribPointer(2, 4, GL.UNSIGNED_BYTE, 1, sizeof(Vertex), (void*)16);

            ushort* indices = stackalloc ushort[] { 0, 1, 2, 0, 2, 3 };

            gl.GenBuffers(1, &name);
            indexBuffer = name;
            gl.BindBuffer(GL.ELEMENT_ARRAY_BUFFER, indexBuffer);
            gl.BufferData(GL.ELEMENT_ARRAY_BUFFER, 6 * sizeof(ushort), indices, GL.STATIC_DRAW);

            uint* texels = stackalloc uint[] { 0xFF0000FF, 0xFF00FF00, 0xFFFF0000, 0xFFFFFFFF }; // ABGR

            gl.GenTextures(1, &name);
            texture = name;
            gl.BindTexture(GL.TEXTURE_2D, texture);
            gl.TexImage2D(GL.TEXTURE_2D, 0, (int)GL.RGBA8, 2, 2, 0, GL.RGBA, GL.UNSIGNED_BYTE, texels);
            gl.TexParameteri(GL.TEXTURE_2D, GL.TEXTURE_MIN_FILTER, (int)GL.NEAREST);
            gl.TexParameteri(GL.TEXTURE_2D, GL.TEXTURE_MAG_FILTER, (int)GL.NEAREST);

            gl.Check("setup");
        }

        /// <summary>
        /// A renderer behind types every copy of this assembly shares: draw (width, height; returns the quarters' colors as
        /// drawn, 0xRRGGBB), and close. Called by reflection in another copy (<see cref="ContextCheck"/>).
        /// </summary>
        public static (Func<int, int, uint[]> Draw, Action Close) Open(int type, nint window, uint tint)
        {
            var renderer = new QuadRenderer((NativeWindowType)type, window, tint);

            return (renderer.Draw, renderer.Dispose);
        }

        public GLContext Context => context;

        public string Description => gl.GetString(GL.VERSION) + ", " + gl.GetString(GL.RENDERER);

        public uint[] Draw(int width, int height)
        {
            context.MakeCurrent();

            gl.Viewport(0, 0, width, height);
            gl.ClearColor(0, 0, 0, 1);
            gl.Clear(GL.COLOR_BUFFER_BIT);

            Vertex* vertices = stackalloc Vertex[]
            {
                new Vertex { Position = new Vector2(0, 0), TexturePosition = new Vector2(0, 0), Color = tint },
                new Vertex { Position = new Vector2(width, 0), TexturePosition = new Vector2(1, 0), Color = tint },
                new Vertex { Position = new Vector2(width, height), TexturePosition = new Vector2(1, 1), Color = tint },
                new Vertex { Position = new Vector2(0, height), TexturePosition = new Vector2(0, 1), Color = tint },
            };

            // System.Numerics' matrices are in memory as OpenGL wants them
            Matrix4x4 matrix = Matrix4x4.CreateOrthographicOffCenter(0, width, height, 0, -1, 1);

            gl.UseProgram(program);
            gl.UniformMatrix4fv(projection, 1, 0, (float*)&matrix);
            gl.BindTexture(GL.TEXTURE_2D, texture);
            gl.BindVertexArray(vertexArray);
            gl.BindBuffer(GL.ARRAY_BUFFER, vertexBuffer);
            gl.BufferData(GL.ARRAY_BUFFER, 4 * sizeof(Vertex), vertices, GL.STREAM_DRAW);
            gl.DrawElements(GL.TRIANGLES, 6, GL.UNSIGNED_SHORT, null);

            uint[] colors =
            [
                Pixel(width / 4, height / 4, height), Pixel(width * 3 / 4, height / 4, height),
                Pixel(width / 4, height * 3 / 4, height), Pixel(width * 3 / 4, height * 3 / 4, height)
            ];

            gl.Check("draw");
            context.SwapBuffers();

            return colors;
        }

        uint Pixel(int x, int y, int height)
        {
            byte* pixel = stackalloc byte[4];

            gl.ReadPixels(x, height - 1 - y, 1, 1, GL.RGBA, GL.UNSIGNED_BYTE, pixel);

            return ((uint)pixel[0] << 16) | ((uint)pixel[1] << 8) | pixel[2];
        }

        public void Dispose() => context.Dispose(); // everything in it goes with it
    }
}
