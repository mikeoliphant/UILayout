using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using FreeTypeSharp;
using static FreeTypeSharp.FT;

namespace ImageSheetProcessor
{
    /// <summary>A glyph's metrics, in whole pixels (FreeType's 26.6 values floored).</summary>
    public struct FreeTypeGlyphMetrics
    {
        public int Width;
        public int Height;
        public int BearingY;
        public int Advance;
    }

    /// <summary>A rendered glyph: 8-bit coverage, Width x Height, rows Pitch bytes apart.</summary>
    public class FreeTypeGlyphBitmap
    {
        public int Width;
        public int Height;
        public int Pitch;
        public int Left;
        public int Top;
        public byte[] Coverage;
    }

    /// <summary>
    /// A font face loaded with FreeType (FreeTypeSharp), from the font file's bytes, at one pixel size. Only what
    /// AddFont needs, so the unsafe calls stay here.
    /// </summary>
    public unsafe class FreeTypeFace : IDisposable
    {
        FT_LibraryRec_* library;
        FT_FaceRec_* face;
        GCHandle dataHandle;

        static FreeTypeFace()
        {
            // FreeTypeSharp bundles FreeType for Windows, Linux x64 and macOS, but not Linux arm64: there, use the
            // system's (libfreetype6, which every desktop Linux has). FreeTypeSharp sets the assembly's DLL import
            // resolver itself, so this is the fallback .NET calls once normal loading has failed.
            AssemblyLoadContext.Default.ResolvingUnmanagedDll += ResolveSystemFreeType;
        }

        static IntPtr ResolveSystemFreeType(Assembly assembly, string libraryName)
        {
            if ((assembly != typeof(FT).Assembly) || !OperatingSystem.IsLinux())
                return IntPtr.Zero;

            return NativeLibrary.TryLoad("libfreetype.so.6", out IntPtr handle) ? handle : IntPtr.Zero;
        }

        public FreeTypeFace(byte[] fontData)
        {
            // FreeType reads the data while the face is open, so it stays pinned until Dispose
            dataHandle = GCHandle.Alloc(fontData, GCHandleType.Pinned);

            FT_LibraryRec_* newLibrary;

            Check(FT_Init_FreeType(&newLibrary), "FT_Init_FreeType");

            library = newLibrary;

            FT_FaceRec_* newFace;

            Check(FT_New_Memory_Face(library, (byte*)dataHandle.AddrOfPinnedObject(), fontData.Length, 0, &newFace),
                "FT_New_Memory_Face");

            face = newFace;
        }

        public void SetPixelSize(uint pixelHeight)
        {
            Check(FT_Set_Pixel_Sizes(face, 0, pixelHeight), "FT_Set_Pixel_Sizes");
        }

        /// <summary>The line spacing at the current size.</summary>
        public int LineHeight
        {
            get { return Floor(face->size->metrics.height); }
        }

        /// <summary>Whether the face has a (legacy) kerning table.</summary>
        public bool HasKerning
        {
            get { return ((long)face->face_flags & (1 << 6)) != 0; } // FT_FACE_FLAG_KERNING
        }

        /// <summary>The glyph index of a character, 0 if the face has no glyph for it.</summary>
        public uint GetGlyphIndex(char ch)
        {
            return FT_Get_Char_Index(face, ch);
        }

        public int GetKerning(uint leftGlyph, uint rightGlyph)
        {
            FT_Vector_ kerning;

            Check(FT_Get_Kerning(face, leftGlyph, rightGlyph, FT_Kerning_Mode_.FT_KERNING_DEFAULT, &kerning),
                "FT_Get_Kerning");

            return Floor(kerning.x);
        }

        public FreeTypeGlyphMetrics LoadGlyph(uint glyphIndex)
        {
            Check(FT_Load_Glyph(face, glyphIndex, FT_LOAD.FT_LOAD_DEFAULT), "FT_Load_Glyph");

            FT_Glyph_Metrics_ metrics = face->glyph->metrics;

            return new FreeTypeGlyphMetrics
            {
                Width = Floor(metrics.width),
                Height = Floor(metrics.height),
                BearingY = Floor(metrics.horiBearingY),
                Advance = Floor(metrics.horiAdvance)
            };
        }

        /// <summary>Renders the glyph last loaded with <see cref="LoadGlyph"/> (8-bit coverage).</summary>
        public FreeTypeGlyphBitmap RenderGlyph()
        {
            FT_GlyphSlotRec_* glyph = face->glyph;

            Check(FT_Render_Glyph(glyph, FT_Render_Mode_.FT_RENDER_MODE_NORMAL), "FT_Render_Glyph");

            FT_Bitmap_ bitmap = glyph->bitmap;

            if (bitmap.pixel_mode != FT_Pixel_Mode_.FT_PIXEL_MODE_GRAY)
                throw new InvalidDataException("Only 8-bit gray glyphs are supported (not " + bitmap.pixel_mode + ")");

            int pitch = Math.Abs(bitmap.pitch);
            byte[] coverage = new byte[pitch * (int)bitmap.rows];

            if (coverage.Length > 0)
                Marshal.Copy((IntPtr)bitmap.buffer, coverage, 0, coverage.Length);

            return new FreeTypeGlyphBitmap
            {
                Width = (int)bitmap.width,
                Height = (int)bitmap.rows,
                Pitch = pitch,
                Left = glyph->bitmap_left,
                Top = glyph->bitmap_top,
                Coverage = coverage
            };
        }

        public void Dispose()
        {
            if (face != null)
            {
                FT_Done_Face(face);

                face = null;
            }

            if (library != null)
            {
                FT_Done_FreeType(library);

                library = null;
            }

            if (dataHandle.IsAllocated)
                dataHandle.Free();
        }

        // 26.6 fixed point to whole pixels, rounded down
        static int Floor(IntPtr value)
        {
            return (int)((long)value >> 6);
        }

        static void Check(FT_Error error, string call)
        {
            if (error != FT_Error.FT_Err_Ok)
                throw new InvalidOperationException(call + " failed: " + error);
        }
    }
}
