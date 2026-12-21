using System;
using System.Collections.Generic;
using System.Drawing;
using System.Numerics;
using System.Runtime.InteropServices;

namespace UILayout
{
    public class EditableImage : UIColorCanvas
    {
        public UIImage Image { get; private set; }

        public override int ImageWidth { get { return Image.Width; } }
        public override int ImageHeight { get { return Image.Height; } }
        public override Rectangle ImageRectangle { get { return new Rectangle(0, 0, Image.Width, Image.Height); } }

        int imageWidth;
        int imageHeight;

        public EditableImage()
        {
            penColor = UIColor.White;
        }

        public EditableImage(int imageWidth, int imageHeight)
            : this()
        {
            this.imageWidth = imageWidth;
            this.imageHeight = imageHeight;

            canvasData = new UIColor[imageWidth * imageHeight];

            Image = new UIImage(imageWidth, imageHeight);
        }

        public EditableImage(UIImage image)
        {
            SetImage(image, cacheData: true);
        }

        public void SetImage(UIImage image, bool cacheData)
        {
            this.Image = image;

            imageWidth = image.Width;
            imageHeight = image.Height;

            if (cacheData)
               canvasData = image.GetData();
        }

        //public EditableImage(int width, int height, bool createTexture)
        //{
        //    CreateImage(width, height, createTexture);
        //}

        //public virtual void CreateImage(int width, int height, bool createTexture)
        //{
        //    Image = createTexture ? new UIImage(width, height) : new DummyImage(width, height, cacheData: true);
        //}

        public void UpdateImageData()
        {
            Image.SetData(canvasData);
        }
    }
}
