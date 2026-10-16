/*
    This file is part of MTF Sound Tool.
    MTF Sound Tool is free software: you can redistribute it
    and/or modify it under the terms of the GNU General Public License
    as published by the Free Software Foundation, either version 3 of
    the License, or (at your option) any later version.
    MTF Sound Tool is distributed in the hope that it will
    be useful, but WITHOUT ANY WARRANTY; without even the implied
    warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.
    See the GNU General Public License for more details.
    You should have received a copy of the GNU General Public License
    along with MTF Sound Tool. If not, see <https://www.gnu.org/licenses/>6.
*/

using System.IO;
using MTF.SoundTool.Base.Helpers;
using Xunit;

namespace MTF.SoundTool.Tests
{
    public class SoundFormatTests
    {
        [Fact]
        public void DetectFormat_RecognizesEverySupportedFormat()
        {
            using (TempDirectory Temp = new TempDirectory())
            {
                short[] Samples = TestAudio.Sine(2000, 1, 32000);
                string WAVEPath = Temp.File("a.bin");
                string XSEWPath = Temp.File("b.bin");
                string FWSEPath = Temp.File("c.bin");
                string MCAPath = Temp.File("d.bin");

                WAVEHelper.WriteWAVE(WAVEPath, TestAudio.CreateWAVE(Samples, 1, 32000));
                XSEWHelper.WriteXSEW(XSEWPath, XSEWHelper.ConvertToXSEW(TestAudio.CreateWAVE(Samples, 1, 32000)));
                FWSEHelper.WriteFWSE(FWSEPath, FWSEHelper.ConvertToFWSE(TestAudio.CreateWAVE(Samples, 1, 32000)));
                MCA3DSHelper.WriteMCA(MCAPath, MCA3DSHelper.ConvertToMCA(TestAudio.CreateWAVE(Samples, 1, 32000)));

                Assert.Equal(SoundFormatHelper.WAVE, SoundFormatHelper.DetectFormat(WAVEPath, out _));
                Assert.Equal(SoundFormatHelper.XSEW, SoundFormatHelper.DetectFormat(XSEWPath, out _));
                Assert.Equal(SoundFormatHelper.FWSE, SoundFormatHelper.DetectFormat(FWSEPath, out _));
                Assert.Equal(SoundFormatHelper.MADP, SoundFormatHelper.DetectFormat(MCAPath, out _));
                Assert.IsType<Base.Types.MCA3DS>(SoundFormatHelper.ReadSoundFile(MCAPath, SoundFormatHelper.MADP));
            }
        }

        [Fact]
        public void DetectFormat_ReportsUnknownAndInvalidFiles()
        {
            using (TempDirectory Temp = new TempDirectory())
            {
                string UnknownPath = Temp.File("unknown.ogg");
                string EmptyPath = Temp.File("empty.wav");
                string BrokenPath = Temp.File("broken.fwse");

                File.WriteAllBytes(UnknownPath, new byte[] { (byte)'O', (byte)'g', (byte)'g', (byte)'S', 0, 0, 0, 0 });
                File.WriteAllBytes(EmptyPath, new byte[0]);
                File.WriteAllBytes(BrokenPath, new byte[] { (byte)'F', (byte)'W', (byte)'S', (byte)'E', 9, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 });

                Assert.Null(SoundFormatHelper.DetectFormat(UnknownPath, out string UnknownError));
                Assert.Contains("Unknown file format", UnknownError);
                Assert.Null(SoundFormatHelper.DetectFormat(EmptyPath, out string EmptyError));
                Assert.Contains("empty.wav", EmptyError);
                Assert.Null(SoundFormatHelper.DetectFormat(BrokenPath, out string BrokenError));
                Assert.Contains("Unsupported file version", BrokenError);
            }
        }
    }
}
