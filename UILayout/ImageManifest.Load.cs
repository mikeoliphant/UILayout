using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Xml.Serialization;

namespace UILayout
{
    public partial class ImageManifest
    {
        /// <summary>
        /// Adds a manifest's images and fonts to a layout, by name (<see cref="Layout.AddImageManifest"/>): each uses
        /// its sheet of the density nearest the layout's <see cref="Layout.ImageDensity"/>.
        /// </summary>
        // XmlSerializer finds the classes it fills in by reflection, so a trimmed app has to be told to keep them: all that a manifest
        // is made of. Add a new one here too: the warning is silenced, so the build won't say that it's missing.
        [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(ImageManifest))]
        [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(ImageManifestSheet))]
        [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(ImageManifestSheetImage))]
        [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(SpriteFontDefinition))]
        [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(SpriteFontGlyph))]
        [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(SpriteFontKernPair))]
        [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(List<>))]
        [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The classes of the manifest are kept, above")]
        public static void Load(ContentLoader loader, Stream manifestStream, Layout layout)
        {
            XmlSerializer serializer = new XmlSerializer(typeof(ImageManifest));

            ImageManifest manifest = serializer.Deserialize(manifestStream) as ImageManifest;

            layout.AddImageManifest(loader, manifest);
        }
    }
}
