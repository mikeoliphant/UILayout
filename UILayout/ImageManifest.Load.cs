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
        public static void Load(ContentLoader loader, Stream manifestStream, Layout layout)
        {
            XmlSerializer serializer = new XmlSerializer(typeof(ImageManifest));

            ImageManifest manifest = serializer.Deserialize(manifestStream) as ImageManifest;

            foreach (ImageManifestSheet sheet in manifest.SpriteSheets)
            {
                UIImage sheetImage = null;

                sheetImage = loader.LoadImage(sheet.SheetName);
                sheetImage.Density = sheet.Density;

                foreach (ImageManifestSheetImage image in sheet.Images)
                {
                    UIImage uiImage = new UIImage(sheetImage);
                    uiImage.XOffset = image.XOffset;
                    uiImage.YOffset = image.YOffset;
                    uiImage.Width = image.Width;
                    uiImage.Height = image.Height;
                    uiImage.Density = sheet.Density;

                    layout.AddImage(image.ImageName, uiImage);

                    if (image.ImageName == WhitePixelName)
                        layout.AddSheetWhitePixel(uiImage);
                }
            }

            foreach (ImageManifestSheet sheet in manifest.SpriteSheets)
            {
                foreach (SpriteFontDefinition fontDefinition in sheet.Fonts)
                {
                    UIFont font = UIFont.FromSpriteFont(fontDefinition);

                    if (font != null)
                        layout.AddFont(fontDefinition.Name, font);
                }
            }
        }
    }
}
