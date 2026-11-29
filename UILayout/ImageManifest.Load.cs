using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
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
        public static void Load(ContentLoader loader, Stream manifestStream, Layout layout)
        {
            XmlSerializer serializer = new XmlSerializer(typeof(ImageManifest));

            ImageManifest manifest = serializer.Deserialize(manifestStream) as ImageManifest;

            layout.AddImageManifest(loader, manifest);
        }
    }
}
