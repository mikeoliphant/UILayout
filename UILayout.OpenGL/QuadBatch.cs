using System;
using System.Numerics;
using System.Runtime.InteropServices;

namespace UILayout
{
    /// <summary>A corner of a quad: where it is, which part of the texture is there, and the color that multiplies it
    /// (premultiplied by its alpha, as textures are).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct QuadVertex
    {
        public Vector3 Position;

        /// <summary>0 to 1 over the texture, (0, 0) its first pixel's corner.</summary>
        public Vector2 TexturePosition;

        public UIColor Color;
    }

    /// <summary>
    /// Draws many textured quads with few calls: they're collected in the order they're added, and drawn together when the
    /// texture changes, when there's no more room, and at the end.
    ///
    /// It grew out of ChartPlayer's QuadBatch. The idea of a batch that hides the draw calls is best known from the SpriteBatch
    /// of Microsoft's XNA and of MonoGame, which UILayout drew with before; this isn't a port of either, and has none of their
    /// code.
    /// </summary>
    public unsafe class QuadBatch : IDisposable
    {
        const string VertexShader = """
            in vec3 position;
            in vec2 texturePosition;
            in vec4 color;
            uniform mat4 transform;
            out vec2 uv;
            out vec4 tint;
            void main()
            {
                gl_Position = transform * vec4(position, 1.0);
                uv = texturePosition;
                tint = color;
            }
            """;

        const string FragmentShader = """
            in vec2 uv;
            in vec4 tint;
            uniform sampler2D image;
            out vec4 result;
            void main()
            {
                result = texture(image, uv) * tint;
            }
            """;

        /// <summary>The most quads that 16-bit indices reach.</summary>
        public const int MaxQuads = 65536 / 4;

        readonly GpuDevice device;
        readonly GL gl;
        readonly QuadVertex[] vertices;
        readonly uint program, vertexArray, vertexBuffer, indexBuffer;
        readonly int transformLocation;

        Matrix4x4 transform;
        Texture texture;
        int numQuads;
        bool begun, disposed, pointSampled;

        /// <param name="device">The device to draw with, current on the calling thread.</param>
        /// <param name="maxQuads">How many quads are drawn at once, at most <see cref="MaxQuads"/>. More can be added: they are drawn
        /// in several goes.</param>
        public QuadBatch(GpuDevice device, int maxQuads)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(maxQuads, 1);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(maxQuads, MaxQuads);

            this.device = device;
            gl = device.GL;
            vertices = new QuadVertex[maxQuads * 4];

            program = gl.CreateProgram(VertexShader, FragmentShader, "position", "texturePosition", "color");
            transformLocation = gl.GetUniformLocation(program, "transform");

            uint name;

            // OpenGL ES 2 has none: what it would hold is set for each draw
            if (!gl.IsES2)
            {
                gl.GenVertexArrays(1, &name);
                vertexArray = name;
                gl.BindVertexArray(vertexArray);
            }

            gl.GenBuffers(1, &name);
            vertexBuffer = name;
            gl.BindBuffer(GL.ARRAY_BUFFER, vertexBuffer);

            SetAttributes();

            // Two triangles for every four vertices: always the same, so they're set once
            ushort[] quadIndices = { 0, 1, 2, 0, 2, 3 };
            ushort[] indices = new ushort[maxQuads * 6];

            for (int i = 0; i < indices.Length; i++)
                indices[i] = (ushort)(quadIndices[i % 6] + ((i / 6) * 4));

            gl.GenBuffers(1, &name);
            indexBuffer = name;
            gl.BindBuffer(GL.ELEMENT_ARRAY_BUFFER, indexBuffer);

            fixed (ushort* data = indices)
                gl.BufferData(GL.ELEMENT_ARRAY_BUFFER, indices.Length * sizeof(ushort), data, GL.STATIC_DRAW);

            if (!gl.IsES2) gl.BindVertexArray(0);

            gl.Check("making a quad batch");
        }

        // Where the shader finds the vertices, in the buffer that's bound
        void SetAttributes()
        {
            gl.EnableVertexAttribArray(0);
            gl.EnableVertexAttribArray(1);
            gl.EnableVertexAttribArray(2);
            gl.VertexAttribPointer(0, 3, GL.FLOAT, 0, sizeof(QuadVertex), (void*)0);
            gl.VertexAttribPointer(1, 2, GL.FLOAT, 0, sizeof(QuadVertex), (void*)12);
            gl.VertexAttribPointer(2, 4, GL.UNSIGNED_BYTE, 1, sizeof(QuadVertex), (void*)20);
        }

        /// <summary>
        /// For quads seen at an angle, as a floor in 3D: up to how many samples are taken along the direction the texture shrinks
        /// most in, so it stays sharp in the other (4 is common, 16 most GPUs' limit). 1, the default, for the usual smoothing. Only
        /// textures with mipmaps gain much by it.
        /// </summary>
        public int MaxAnisotropy { get; set; } = 1;

        /// <summary>
        /// Whether textures are point sampled: each pixel drawn is the nearest one of the texture, so pixel art keeps its hard
        /// edges when it's enlarged. False, the default, blends the ones around it. Quads added before a change keep what was set.
        /// </summary>
        public bool PointSampled
        {
            get => pointSampled;

            set
            {
                if (value == pointSampled) return;

                if (begun) Flush();

                pointSampled = value;
            }
        }

        /// <summary>Starts a batch. The transform takes the quads' positions to OpenGL's clip space.</summary>
        public void Begin(in Matrix4x4 transform)
        {
            ObjectDisposedException.ThrowIf(disposed, this);

            if (begun) throw new InvalidOperationException("The quad batch has begun already");

            begun = true;
            numQuads = 0;
            texture = null;
            this.transform = transform;
        }

        /// <summary>
        /// Adds a quad, to be drawn over the ones before it. Fill the four vertices it returns, going around the quad, before the
        /// next call.
        /// </summary>
        public Span<QuadVertex> AddQuad(Texture quadTexture)
        {
            if (!begun) throw new InvalidOperationException("The quad batch hasn't begun");

            if ((quadTexture != texture) || (numQuads * 4 == vertices.Length))
            {
                Flush();

                texture = quadTexture;
            }

            return vertices.AsSpan(4 * numQuads++, 4);
        }

        /// <summary>Draws what's left.</summary>
        public void End()
        {
            if (!begun) throw new InvalidOperationException("The quad batch hasn't begun");

            Flush();

            texture = null;
            begun = false;
        }

        /// <summary>Draws the quads added so far, so that something else can be drawn over them. The batch goes on.</summary>
        public void Flush()
        {
            if (!begun) throw new InvalidOperationException("The quad batch hasn't begun");

            if (numQuads == 0) return;

            // Everything it depends on, each time: something else may have been drawn since
            gl.Disable(GL.DEPTH_TEST);
            gl.Disable(GL.CULL_FACE);
            gl.Enable(GL.BLEND);
            gl.BlendFunc(GL.ONE, GL.ONE_MINUS_SRC_ALPHA); // premultiplied alpha

            gl.UseProgram(program);

            // System.Numerics' matrices are in memory as OpenGL wants them
            fixed (Matrix4x4* matrix = &transform)
                gl.UniformMatrix4fv(transformLocation, 1, 0, (float*)matrix);

            texture.Bind(MaxAnisotropy, pointSampled: pointSampled);

            if (!gl.IsES2) gl.BindVertexArray(vertexArray);

            gl.BindBuffer(GL.ARRAY_BUFFER, vertexBuffer);

            if (gl.IsES2)
            {
                SetAttributes();

                gl.BindBuffer(GL.ELEMENT_ARRAY_BUFFER, indexBuffer);
            }

            // New storage each time, so it doesn't wait for the draw before to be done with the old
            fixed (QuadVertex* data = vertices)
                gl.BufferData(GL.ARRAY_BUFFER, numQuads * 4 * sizeof(QuadVertex), data, GL.STREAM_DRAW);

            gl.DrawElements(GL.TRIANGLES, numQuads * 6, GL.UNSIGNED_SHORT, null);

            if (!gl.IsES2) gl.BindVertexArray(0);

            numQuads = 0;
        }

        /// <summary>Call with the device current.</summary>
        public void Dispose()
        {
            if (disposed) return;

            disposed = true;

            uint name = vertexArray;

            if (!gl.IsES2) gl.DeleteVertexArrays(1, &name);

            name = vertexBuffer;
            gl.DeleteBuffers(1, &name);

            name = indexBuffer;
            gl.DeleteBuffers(1, &name);

            gl.DeleteProgram(program);
        }
    }
}
