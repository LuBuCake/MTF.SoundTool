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

using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace MTF.SoundTool.Base.Helpers
{
    public static class WebHelper
    {
        private static readonly HttpClient Client = CreateClient();

        private static HttpClient CreateClient()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;

            HttpClient NewClient = new HttpClient();
            NewClient.DefaultRequestHeaders.UserAgent.ParseAdd("MTF.SoundTool");

            return NewClient;
        }

        public static async Task<bool> TestConnection(string Url, int Timeout = 5000)
        {
            try
            {
                using (CancellationTokenSource CTS = new CancellationTokenSource(Timeout))
                using (HttpRequestMessage Request = new HttpRequestMessage(HttpMethod.Head, Url))
                using (HttpResponseMessage Response = await Client.SendAsync(Request, CTS.Token).ConfigureAwait(false))
                    return Response.StatusCode == HttpStatusCode.OK;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static Task<string> DownloadString(string Url)
        {
            return Client.GetStringAsync(Url);
        }

        public static async Task DownloadFile(string Url, string FilePath, IProgress<int> Progress = null)
        {
            using (HttpResponseMessage Response = await Client.GetAsync(Url, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false))
            {
                Response.EnsureSuccessStatusCode();

                long Total = Response.Content.Headers.ContentLength ?? 0;
                long Received = 0;
                byte[] Buffer = new byte[81920];
                int Count;

                using (Stream Source = await Response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                using (FileStream FS = new FileStream(FilePath, FileMode.Create, FileAccess.Write))
                {
                    while ((Count = await Source.ReadAsync(Buffer, 0, Buffer.Length).ConfigureAwait(false)) > 0)
                    {
                        await FS.WriteAsync(Buffer, 0, Count).ConfigureAwait(false);
                        Received += Count;

                        if (Total > 0)
                            Progress?.Report((int)(Received * 100 / Total));
                    }
                }
            }
        }
    }
}
