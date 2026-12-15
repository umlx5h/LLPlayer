using System.Linq;

using FlyleafLib.MediaFramework.MediaDemuxer;
using FlyleafLib.MediaFramework.MediaPlaylist;
using FlyleafLib.MediaFramework.MediaStream;
using FlyleafLib.MediaPlayer;
using FlyleafLib.Plugins;

namespace FlyleafLib.MediaFramework.MediaContext;

public partial class DecoderContext
{
    private long _subtitleSelectionRevision;
    public long SubtitleSelectionRevision => Interlocked.Read(ref _subtitleSelectionRevision);
    public void NotifyManualSubtitleSelection() => Interlocked.Increment(ref _subtitleSelectionRevision);

    public sealed class PreferredSubtitlesUnavailableEventArgs(long sessionId, long revision, PlaylistItem item,
        Language primary, Language secondary) : EventArgs
    {
        public long SessionId { get; } = sessionId;
        public long Revision { get; } = revision;
        public PlaylistItem Item { get; } = item;
        public Language Primary { get; } = primary;
        public Language Secondary { get; } = secondary;
    }

    public event EventHandler<PreferredSubtitlesUnavailableEventArgs> PreferredSubtitlesUnavailable;

    #region Events
    public event EventHandler<OpenCompletedArgs>                        OpenCompleted;
    public event EventHandler<OpenSessionCompletedArgs>                 OpenSessionCompleted;
    public event EventHandler<OpenSubtitlesCompletedArgs>               OpenSubtitlesCompleted;
    public event EventHandler<OpenPlaylistItemCompletedArgs>            OpenPlaylistItemCompleted;

    public event EventHandler<OpenAudioStreamCompletedArgs>             OpenAudioStreamCompleted;
    public event EventHandler<OpenVideoStreamCompletedArgs>             OpenVideoStreamCompleted;
    public event EventHandler<OpenSubtitlesStreamCompletedArgs>         OpenSubtitlesStreamCompleted;
    public event EventHandler<OpenDataStreamCompletedArgs>              OpenDataStreamCompleted;

    public event EventHandler<OpenExternalAudioStreamCompletedArgs>     OpenExternalAudioStreamCompleted;
    public event EventHandler<OpenExternalVideoStreamCompletedArgs>     OpenExternalVideoStreamCompleted;
    public event EventHandler<OpenExternalSubtitlesStreamCompletedArgs> OpenExternalSubtitlesStreamCompleted;

    public class OpenCompletedArgs
    {
        public string       Url;
        public Stream       IOStream;
        public string       Error;
        public bool         Success => Error == null;
        public OpenCompletedArgs(string url = null, Stream iostream = null, string error = null) { Url = url; IOStream = iostream; Error = error; }
    }
    public class OpenSubtitlesCompletedArgs
    {
        public string       Url;
        public string       Error;
        public bool         Success => Error == null;
        public OpenSubtitlesCompletedArgs(string url = null, string error = null) { Url = url; Error = error; }
    }
    public class OpenSessionCompletedArgs
    {
        public Session      Session;
        public string       Error;
        public bool         Success => Error == null;
        public OpenSessionCompletedArgs(Session session = null, string error = null) { Session = session; Error = error; }
    }
    public class OpenPlaylistItemCompletedArgs
    {
        public PlaylistItem Item;
        public PlaylistItem OldItem;
        public string       Error;
        public bool         Success => Error == null;
        public OpenPlaylistItemCompletedArgs(PlaylistItem item = null, PlaylistItem oldItem = null, string error = null) {  Item = item; OldItem = oldItem; Error = error; }
    }
    public class StreamOpenedArgs
    {
        public StreamBase   Stream;
        public StreamBase   OldStream;
        public string       Error;
        public bool         Success => Error == null;
        public StreamOpenedArgs(StreamBase stream = null, StreamBase oldStream = null, string error = null) { Stream = stream; OldStream= oldStream; Error = error; }
    }
    public class OpenAudioStreamCompletedArgs : StreamOpenedArgs
    {
        public new AudioStream Stream   => (AudioStream)base.Stream;
        public new AudioStream OldStream=> (AudioStream)base.OldStream;
        public OpenAudioStreamCompletedArgs(AudioStream stream = null, AudioStream oldStream = null, string error = null): base(stream, oldStream, error) { }
    }
    public class OpenVideoStreamCompletedArgs : StreamOpenedArgs
    {
        public new VideoStream Stream   => (VideoStream)base.Stream;
        public new VideoStream OldStream=> (VideoStream)base.OldStream;
        public OpenVideoStreamCompletedArgs(VideoStream stream = null, VideoStream oldStream = null, string error = null): base(stream, oldStream, error) { }
    }
    public class OpenSubtitlesStreamCompletedArgs : StreamOpenedArgs
    {
        public new SubtitlesStream Stream   => (SubtitlesStream)base.Stream;
        public new SubtitlesStream OldStream=> (SubtitlesStream)base.OldStream;
        public OpenSubtitlesStreamCompletedArgs(SubtitlesStream stream = null, SubtitlesStream oldStream = null, string error = null): base(stream, oldStream, error) { }
    }
    public class OpenDataStreamCompletedArgs : StreamOpenedArgs
    {
        public new DataStream Stream => (DataStream)base.Stream;
        public new DataStream OldStream => (DataStream)base.OldStream;
        public OpenDataStreamCompletedArgs(DataStream stream = null, DataStream oldStream = null, string error = null) : base(stream, oldStream, error) { }
    }
    public class ExternalStreamOpenedArgs : EventArgs
    {
        public ExternalStream   ExtStream;
        public ExternalStream   OldExtStream;
        public string           Error;
        public bool             Success => Error == null;
        public ExternalStreamOpenedArgs(ExternalStream extStream = null, ExternalStream oldExtStream = null, string error = null) { ExtStream = extStream; OldExtStream= oldExtStream; Error = error; }
    }
    public class OpenExternalAudioStreamCompletedArgs : ExternalStreamOpenedArgs
    {
        public new ExternalAudioStream ExtStream   => (ExternalAudioStream)base.ExtStream;
        public new ExternalAudioStream OldExtStream=> (ExternalAudioStream)base.OldExtStream;
        public OpenExternalAudioStreamCompletedArgs(ExternalAudioStream extStream = null, ExternalAudioStream oldExtStream = null, string error = null) : base(extStream, oldExtStream, error) { }
    }
    public class OpenExternalVideoStreamCompletedArgs : ExternalStreamOpenedArgs
    {
        public new ExternalVideoStream ExtStream   => (ExternalVideoStream)base.ExtStream;
        public new ExternalVideoStream OldExtStream=> (ExternalVideoStream)base.OldExtStream;
        public OpenExternalVideoStreamCompletedArgs(ExternalVideoStream extStream = null, ExternalVideoStream oldExtStream = null, string error = null) : base(extStream, oldExtStream, error) { }
    }
    public class OpenExternalSubtitlesStreamCompletedArgs : ExternalStreamOpenedArgs
    {
        public new ExternalSubtitlesStream ExtStream   => (ExternalSubtitlesStream)base.ExtStream;
        public new ExternalSubtitlesStream OldExtStream=> (ExternalSubtitlesStream)base.OldExtStream;
        public OpenExternalSubtitlesStreamCompletedArgs(ExternalSubtitlesStream extStream = null, ExternalSubtitlesStream oldExtStream = null, string error = null) : base(extStream, oldExtStream, error) { }
    }

    private void OnOpenCompleted(OpenCompletedArgs args = null)
    {
        if (shouldDispose)
        {
            Dispose();
            return;
        }

        //VideoDecoder.Renderer?.ClearScreen();
        if (CanInfo) Log.Info($"[Open] {args.Url ?? "None"} {(!args.Success ? " [Error: " + args.Error  + "]": "")}");
        OpenCompleted?.Invoke(this, args);
    }
    private void OnOpenSessionCompleted(OpenSessionCompletedArgs args = null)
    {
        if (shouldDispose)
        {
            Dispose();
            return;
        }

        //VideoDecoder.Renderer?.ClearScreen();
        if (CanInfo) Log.Info($"[OpenSession] {args.Session.Url ?? "None"} - Item: {args.Session.PlaylistItem} {(!args.Success ? " [Error: " + args.Error  + "]": "")}");
        OpenSessionCompleted?.Invoke(this, args);
    }
    private void OnOpenSubtitles(OpenSubtitlesCompletedArgs args = null)
    {
        if (shouldDispose)
        {
            Dispose();
            return;
        }

        if (CanInfo) Log.Info($"[OpenSubtitles] {args.Url ?? "None"} {(!args.Success ? " [Error: " + args.Error  + "]": "")}");
        OpenSubtitlesCompleted?.Invoke(this, args);
    }
    private void OnOpenPlaylistItemCompleted(OpenPlaylistItemCompletedArgs args = null)
    {
        if (shouldDispose)
        {
            Dispose();
            return;
        }

        //VideoDecoder.Renderer?.ClearScreen();
        if (CanInfo) Log.Info($"[OpenPlaylistItem] {(args.OldItem != null ? args.OldItem.Title : "None")} => {(args.Item != null ? args.Item.Title : "None")}{(!args.Success ? " [Error: " + args.Error  + "]": "")}");
        OpenPlaylistItemCompleted?.Invoke(this, args);
    }
    private void OnOpenAudioStreamCompleted(OpenAudioStreamCompletedArgs args = null)
    {
        if (shouldDispose)
        {
            Dispose();
            return;
        }

        ClosedAudioStream = null;

        if (CanInfo) Log.Info($"[OpenAudioStream] #{(args.OldStream != null ? args.OldStream.StreamIndex.ToString() : "_")} => #{(args.Stream != null ? args.Stream.StreamIndex.ToString() : "_")}{(!args.Success ? " [Error: " + args.Error  + "]": "")}");
        OpenAudioStreamCompleted?.Invoke(this, args);
    }
    private void OnOpenVideoStreamCompleted(OpenVideoStreamCompletedArgs args = null)
    {
        if (shouldDispose)
        {
            Dispose();
            return;
        }

        ClosedVideoStream = null;

        if (CanInfo) Log.Info($"[OpenVideoStream] #{(args.OldStream != null ? args.OldStream.StreamIndex.ToString() : "_")} => #{(args.Stream != null ? args.Stream.StreamIndex.ToString() : "_")}{(!args.Success ? " [Error: " + args.Error  + "]": "")}");
        OpenVideoStreamCompleted?.Invoke(this, args);
    }
    private unsafe void OnOpenSubtitlesStreamCompleted(OpenSubtitlesStreamCompletedArgs args = null)
    {
        if (shouldDispose)
        {
            Dispose();
            return;
        }

        // currently not used
        //if (!SubtitlesDecoder.Disposed) // Bitmap Subs Size
        //    VideoDecoder.Renderer?.SubsConfig(SubtitlesDecoder.CodecCtx->width, SubtitlesDecoder.CodecCtx->height);

        if (CanInfo) Log.Info($"[OpenSubtitlesStream] #{(args.OldStream != null ? args.OldStream.StreamIndex.ToString() : "_")} => #{(args.Stream != null ? args.Stream.StreamIndex.ToString() : "_")}{(!args.Success ? " [Error: " + args.Error  + "]": "")}");
        OpenSubtitlesStreamCompleted?.Invoke(this, args);
    }
    private void OnOpenDataStreamCompleted(OpenDataStreamCompletedArgs args = null)
    {
        if (shouldDispose)
        {
            Dispose();
            return;
        }

        if (CanInfo)
            Log.Info($"[OpenDataStream] #{(args.OldStream != null ? args.OldStream.StreamIndex.ToString() : "_")} => #{(args.Stream != null ? args.Stream.StreamIndex.ToString() : "_")}{(!args.Success ? " [Error: " + args.Error + "]" : "")}");
        OpenDataStreamCompleted?.Invoke(this, args);
    }
    private void OnOpenExternalAudioStreamCompleted(OpenExternalAudioStreamCompletedArgs args = null)
    {
        if (shouldDispose)
        {
            Dispose();
            return;
        }

        ClosedAudioStream = null;

        if (CanInfo) Log.Info($"[OpenExternalAudioStream] {(args.OldExtStream != null ? args.OldExtStream.Url : "None")} => {(args.ExtStream != null ? args.ExtStream.Url : "None")}{(!args.Success ? " [Error: " + args.Error  + "]": "")}");
        OpenExternalAudioStreamCompleted?.Invoke(this, args);
    }
    private void OnOpenExternalVideoStreamCompleted(OpenExternalVideoStreamCompletedArgs args = null)
    {
        if (shouldDispose)
        {
            Dispose();
            return;
        }

        ClosedVideoStream = null;

        if (CanInfo) Log.Info($"[OpenExternalVideoStream] {(args.OldExtStream != null ? args.OldExtStream.Url : "None")} => {(args.ExtStream != null ? args.ExtStream.Url : "None")}{(!args.Success ? " [Error: " + args.Error  + "]": "")}");
        OpenExternalVideoStreamCompleted?.Invoke(this, args);
    }
    private void OnOpenExternalSubtitlesStreamCompleted(OpenExternalSubtitlesStreamCompletedArgs args = null)
    {
        if (shouldDispose)
        {
            Dispose();
            return;
        }

        if (CanInfo) Log.Info($"[OpenExternalSubtitlesStream] {(args.OldExtStream != null ? args.OldExtStream.Url : "None")} => {(args.ExtStream != null ? args.ExtStream.Url : "None")}{(!args.Success ? " [Error: " + args.Error  + "]": "")}");
        OpenExternalSubtitlesStreamCompleted?.Invoke(this, args);
    }
    #endregion

    #region Open
    public OpenCompletedArgs Open(string url, bool defaultPlaylistItem = true, bool defaultVideo = true, bool defaultAudio = true, bool defaultSubtitles = true)
        => Open((object)url, defaultPlaylistItem, defaultVideo, defaultAudio, defaultSubtitles);
    public OpenCompletedArgs Open(Stream iostream, bool defaultPlaylistItem = true, bool defaultVideo = true, bool defaultAudio = true, bool defaultSubtitles = true)
        => Open((object)iostream, defaultPlaylistItem, defaultVideo, defaultAudio, defaultSubtitles);

    internal OpenCompletedArgs Open(object input, bool defaultPlaylistItem = true, bool defaultVideo = true, bool defaultAudio = true, bool defaultSubtitles = true)
    {
        OpenCompletedArgs args = new();

        try
        {
            Initialize();

            if (input is Stream iostream)
                Playlist.IOStream = iostream;
            else
                Playlist.Url = input.ToString(); // TBR: check UI update

            args.Url        = Playlist.Url;
            args.IOStream   = Playlist.IOStream;
            args.Error      = Open().Error;

            if (Playlist.Items.Count == 0 && args.Success)
                args.Error = "No playlist items were found";

            if (!args.Success)
                return args;

            if (!defaultPlaylistItem)
                return args;

            args.Error = Open(SuggestItem(), defaultVideo, defaultAudio, defaultSubtitles).Error;

            return args;

        }
        catch (Exception e)
        {
            args.Error = !args.Success ? args.Error + "\r\n" + e.Message : e.Message;
            return args;
        }
        finally
        {
            OnOpenCompleted(args);
        }
    }
    public new OpenSubtitlesCompletedArgs OpenSubtitles(string url)
    {
        OpenSubtitlesCompletedArgs args = new();

        try
        {
            var res = base.OpenSubtitles(url);
            args.Error = res == null ? "No external subtitles stream found" : res.Error;

            if (args.Success)
                args.Error = Open(res.ExternalSubtitlesStream).Error;

            return args;

        }
        catch (Exception e)
        {
            args.Error = !args.Success ? args.Error + "\r\n" + e.Message : e.Message;
            return args;
        }
        finally
        {
            OnOpenSubtitles(args);
        }
    }
    public OpenSessionCompletedArgs Open(Session session)
    {
        OpenSessionCompletedArgs args = new(session);

        try
        {
            // Open
            if (session.Url != null && session.Url != Playlist.Url) // && session.Url != Playlist.DirectUrl)
            {
                args.Error = Open(session.Url, false, false, false, false).Error;
                if (!args.Success)
                    return args;
            }

            // Open Item
            if (session.PlaylistItem != -1)
            {
                args.Error = Open(Playlist.Items[session.PlaylistItem], false, false, false).Error;
                if (!args.Success)
                    return args;
            }

            // Open Streams
            if (session.ExternalVideoStream != -1)
            {
                args.Error = Open(Playlist.Selected.ExternalVideoStreams[session.ExternalVideoStream], false, session.VideoStream).Error;
                if (!args.Success)
                    return args;
            }
            else if (session.VideoStream != -1)
            {
                args.Error = Open(VideoDemuxer.AVStreamToStream[session.VideoStream], false).Error;
                if (!args.Success)
                    return args;
            }

            string tmpErr = null;
            if (session.ExternalAudioStream != -1)
                tmpErr = Open(Playlist.Selected.ExternalAudioStreams[session.ExternalAudioStream], false, session.AudioStream).Error;
            else if (session.AudioStream != -1)
                tmpErr = Open(VideoDemuxer.AVStreamToStream[session.AudioStream], false).Error;

            if (tmpErr != null & VideoStream == null)
            {
                args.Error = tmpErr;
                return args;
            }

            if (session.ExternalSubtitlesUrl != null)
                OpenSubtitles(session.ExternalSubtitlesUrl);
            else if (session.SubtitlesStream != -1)
                Open(VideoDemuxer.AVStreamToStream[session.SubtitlesStream]);

            Config.Audio.SetDelay(session.AudioDelay);

            for (int i = 0; i < subNum; i++)
            {
                Config.Subtitles[i].SetDelay(session.SubtitlesDelay);
            }

            if (session.CurTime > 1 * (long)1000 * 10000)
                Seek(session.CurTime / 10000);

            return args;
        }
        catch (Exception e)
        {
            args.Error = !args.Success ? args.Error + "\r\n" + e.Message : e.Message;
            return args;
        }
        finally
        {
            OnOpenSessionCompleted(args);
        }
    }
    public OpenPlaylistItemCompletedArgs Open(PlaylistItem item, bool defaultVideo = true, bool defaultAudio = true, bool defaultSubtitles = true)
    {
        OpenPlaylistItemCompletedArgs args = new(item);

        try
        {
            long stoppedTime = GetCurTime();
            InitializeSwitch();

            // Disables old item
            if (Playlist.Selected != null)
            {
                args.OldItem = Playlist.Selected;
                Playlist.Selected.Enabled = false;
            }

            if (item == null)
            {
                args.Error = "Cancelled";
                return args;
            }

            Playlist.Selected = item;
            Playlist.Selected.Enabled = true;

            // We reset external streams of the current item and not the old one
            if (Playlist.Selected.ExternalAudioStream != null)
            {
                Playlist.Selected.ExternalAudioStream.Enabled = false;
                Playlist.Selected.ExternalAudioStream = null;
            }

            if (Playlist.Selected.ExternalVideoStream != null)
            {
                Playlist.Selected.ExternalVideoStream.Enabled = false;
                Playlist.Selected.ExternalVideoStream = null;
            }

            for (int i = 0; i < subNum; i++)
            {
                if (Playlist.Selected.ExternalSubtitlesStreams[i] != null)
                {
                    Playlist.Selected.ExternalSubtitlesStreams[i].Enabled = false;
                    Playlist.Selected.ExternalSubtitlesStreams[i] = null;
                }
            }

            args.Error = OpenItem().Error;

            if (!args.Success)
                return args;

            if (Playlist.Selected.Url != null || Playlist.Selected.IOStream != null)
                args.Error = OpenDemuxerInput(VideoDemuxer, Playlist.Selected);

            if (!args.Success)
                return args;

            if (defaultVideo && Config.Video.Enabled)
                args.Error = OpenSuggestedVideo(defaultAudio);
            else if (defaultAudio && Config.Audio.Enabled)
                args.Error = OpenSuggestedAudio();

            if ((defaultVideo || defaultAudio) && AudioStream == null && VideoStream == null)
            {
                args.Error ??= "No audio/video found";

                return args;
            }

            if (defaultSubtitles && Config.Subtitles.Enabled)
            {
                OpenSuggestedSubtitles();
            }

            if (Config.Data.Enabled)
                OpenSuggestedData();

            LoadPlaylistChapters();

            return args;
        }
        catch (Exception e)
        {
            args.Error = !args.Success ? args.Error + "\r\n" + e.Message : e.Message;
            return args;
        }
        finally
        {
            OnOpenPlaylistItemCompleted(args);
        }
    }
    public ExternalStreamOpenedArgs Open(ExternalStream extStream, bool defaultAudio = false, int streamIndex = -1) // -2: None, -1: Suggest, >=0: specified
    {
        ExternalStreamOpenedArgs args = null;

        try
        {
            Demuxer demuxer;

            if (extStream is ExternalVideoStream)
            {
                args = new OpenExternalVideoStreamCompletedArgs((ExternalVideoStream) extStream, Playlist.Selected.ExternalVideoStream);

                if (args.OldExtStream != null)
                    args.OldExtStream.Enabled = false;

                Playlist.Selected.ExternalVideoStream = (ExternalVideoStream) extStream;

                foreach(var plugin in Plugins.Values)
                    plugin.OnOpenExternalVideo();

                demuxer = VideoDemuxer;
            }
            else if (extStream is ExternalAudioStream)
            {
                args = new OpenExternalAudioStreamCompletedArgs((ExternalAudioStream) extStream, Playlist.Selected.ExternalAudioStream);

                if (args.OldExtStream != null)
                    args.OldExtStream.Enabled = false;

                Playlist.Selected.ExternalAudioStream = (ExternalAudioStream) extStream;

                foreach(var plugin in Plugins.Values)
                    plugin.OnOpenExternalAudio();

                demuxer = AudioDemuxer;
            }
            else
            {
                int i = SubtitlesSelectedHelper.CurIndex;
                args = new OpenExternalSubtitlesStreamCompletedArgs((ExternalSubtitlesStream) extStream, Playlist.Selected.ExternalSubtitlesStreams[i]);

                if (args.OldExtStream != null)
                    args.OldExtStream.Enabled = false;

                Playlist.Selected.ExternalSubtitlesStreams[i] = (ExternalSubtitlesStream) extStream;

                if (!Playlist.Selected.ExternalSubtitlesStreams[i].Downloaded)
                    DownloadSubtitles(Playlist.Selected.ExternalSubtitlesStreams[i]);

                foreach(var plugin in Plugins.Values)
                    plugin.OnOpenExternalSubtitles();

                demuxer = SubtitlesDemuxers[i];
            }

            // Open external stream
            args.Error = OpenDemuxerInput(demuxer, extStream); // TBR: When enabling Video it will discard/close audio when on video demuxer

            if (!args.Success)
                return args;

            // Update embedded streams with the external stream pointer
            foreach (var embStream in demuxer.VideoStreams)
                embStream.ExternalStream = extStream;
            foreach (var embStream in demuxer.AudioStreams)
                embStream.ExternalStream = extStream;
            foreach (var embStream in demuxer.SubtitlesStreamsAll)
            {
                embStream.ExternalStream = extStream;
                embStream.ExternalStreamAdded(); // Copies VobSub's .idx file to extradata (based on external url .sub)
            }

            // Open embedded stream
            if (streamIndex != -2)
            {
                StreamBase suggestedStream = null;
                if (streamIndex != -1 && (streamIndex >= demuxer.AVStreamToStream.Count || streamIndex < 0 || demuxer.AVStreamToStream[streamIndex].Type != extStream.Type))
                {
                    args.Error = $"Invalid stream index {streamIndex}";
                    demuxer.Dispose();
                    return args;
                }

                if (demuxer.Type == MediaType.Video)
                    suggestedStream = streamIndex == -1 ? SuggestVideo(demuxer.VideoStreams) : demuxer.AVStreamToStream[streamIndex];
                else if (demuxer.Type == MediaType.Audio)
                    suggestedStream = streamIndex == -1 ? SuggestAudio(demuxer.AudioStreams) : demuxer.AVStreamToStream[streamIndex];
                else if (demuxer.Type == MediaType.Subs)
                {
                    List<Language> langs = Config.Subtitles.Languages.ToList();
                    langs.Add(Language.Unknown);
                    suggestedStream = streamIndex == -1 ? SuggestSubtitles(demuxer.SubtitlesStreamsAll, langs) : demuxer.AVStreamToStream[streamIndex];
                }
                else
                {
                    suggestedStream = demuxer.AVStreamToStream[streamIndex];
                }

                if (suggestedStream == null)
                {
                    demuxer.Dispose();
                    args.Error = "No embedded streams found";
                    return args;
                }

                args.Error = Open(suggestedStream, defaultAudio).Error;
                if (!args.Success)
                    return args;
            }

            LoadPlaylistChapters();

            extStream.Enabled = true;

            return args;
        }
        catch (Exception e)
        {
            args.Error = !args.Success ? args.Error + "\r\n" + e.Message : e.Message;
            return args;
        }
        finally
        {
            if (extStream is ExternalVideoStream)
                OnOpenExternalVideoStreamCompleted((OpenExternalVideoStreamCompletedArgs)args);
            else if (extStream is ExternalAudioStream)
                OnOpenExternalAudioStreamCompleted((OpenExternalAudioStreamCompletedArgs)args);
            else
                OnOpenExternalSubtitlesStreamCompleted((OpenExternalSubtitlesStreamCompletedArgs)args);
        }
    }

    public StreamOpenedArgs OpenVideoStream(VideoStream stream, bool defaultAudio = true)
        => Open(stream, defaultAudio);
    public StreamOpenedArgs OpenAudioStream(AudioStream stream)
        => Open(stream);
    public StreamOpenedArgs OpenSubtitlesStream(SubtitlesStream stream)
        => Open(stream);
    public StreamOpenedArgs OpenDataStream(DataStream stream)
        => Open(stream);
    private StreamOpenedArgs Open(StreamBase stream, bool defaultAudio = false)
    {
        StreamOpenedArgs args = null;

        try
        {
            lock (stream.Demuxer.lockActions)
                lock (stream.Demuxer.lockFmtCtx)
                {
                    if (stream.Type == MediaType.Video && VideoStream != null)
                        VideoDecoder.Renderer?.ClearScreen();

                    var oldStream = stream.Type == MediaType.Video ? VideoStream : (stream.Type == MediaType.Audio ? AudioStream : (StreamBase)DataStream);
                    if (stream.Type == MediaType.Subs)
                    {
                        oldStream = SubtitlesStreams[SubtitlesSelectedHelper.CurIndex];
                    }

                    // Close external demuxers when opening embedded
                    if (stream.Demuxer.Type == MediaType.Video)
                    {
                        // TBR: if (stream.Type == MediaType.Video) | We consider that we can't have Embedded and External Video Streams at the same time
                        if (stream.Type == MediaType.Audio) // TBR: && VideoStream != null)
                        {
                            if (!EnableDecoding) AudioDemuxer.Dispose();
                            if (Playlist.Selected.ExternalAudioStream != null)
                            {
                                Playlist.Selected.ExternalAudioStream.Enabled = false;
                                Playlist.Selected.ExternalAudioStream = null;
                            }
                        }
                        else if (stream.Type == MediaType.Subs)
                        {
                            int i = SubtitlesSelectedHelper.CurIndex;
                            if (!EnableDecoding) SubtitlesDemuxers[i].Dispose();
                            if (Playlist.Selected.ExternalSubtitlesStreams[i] != null)
                            {
                                Playlist.Selected.ExternalSubtitlesStreams[i].Enabled = false;
                                Playlist.Selected.ExternalSubtitlesStreams[i] = null;
                            }
                        }
                        else if (stream.Type == MediaType.Data)
                        {
                            if (!EnableDecoding) DataDemuxer.Dispose();
                        }
                    }
                    else if (!EnableDecoding)
                    {
                        // Disable embeded audio when enabling external audio (TBR)
                        if (stream.Demuxer.Type == MediaType.Audio && stream.Type == MediaType.Audio && AudioStream != null && AudioStream.Demuxer.Type == MediaType.Video)
                        {
                            foreach (var aStream in VideoDemuxer.AudioStreams)
                                VideoDemuxer.DisableStream(aStream);
                        }
                    }

                    // Open Codec / Enable on demuxer
                    if (!EnableDecoding)
                        stream.Demuxer.EnableStream(stream);
                    else if (!GetDecoderPtr(stream).Open(stream))
                    {
                        return stream.Type == MediaType.Video
                        ? (args = new OpenVideoStreamCompletedArgs((VideoStream)stream, (VideoStream)oldStream,             $"Failed to open video stream #{stream.StreamIndex}"))
                        : stream.Type == MediaType.Audio
                        ? (args = new OpenAudioStreamCompletedArgs((AudioStream)stream, (AudioStream)oldStream,             $"Failed to open audio stream #{stream.StreamIndex}"))
                        : stream.Type == MediaType.Subs
                        ? (args = new OpenSubtitlesStreamCompletedArgs((SubtitlesStream)stream, (SubtitlesStream)oldStream, $"Failed to open subtitles stream #{stream.StreamIndex}"))
                        : (args = new OpenDataStreamCompletedArgs((DataStream)stream, (DataStream)oldStream,                $"Failed to open data stream #{stream.StreamIndex}"));
                    }

                    // Open Audio based on new Video Stream (if not the same suggestion)
                    if (defaultAudio && stream.Type == MediaType.Video && Config.Audio.Enabled)
                    {
                        bool requiresChange = true;
                        SuggestAudio(out var aStream, out var aExtStream, VideoDemuxer.AudioStreams);

                        if (AudioStream != null)
                        {
                            // External audio streams comparison
                            if (Playlist.Selected.ExternalAudioStream != null && aExtStream != null && aExtStream.Index == Playlist.Selected.ExternalAudioStream.Index)
                                requiresChange = false;
                            // Embedded audio streams comparison
                            else if (Playlist.Selected.ExternalAudioStream == null && aStream != null && aStream.StreamIndex == AudioStream.StreamIndex)
                                requiresChange = false;
                        }

                        if (!requiresChange)
                        {
                            if (CanDebug) Log.Debug($"Audio no need to follow video");
                        }
                        else
                        {
                             if (aStream != null)
                                Open(aStream);
                            else if (aExtStream != null)
                                Open(aExtStream);

                             //RequiresResync = true;
                        }
                    }

                    return stream.Type == MediaType.Video
                        ? (args = new OpenVideoStreamCompletedArgs((VideoStream)stream, (VideoStream)oldStream))
                        : stream.Type == MediaType.Audio
                        ? (args = new OpenAudioStreamCompletedArgs((AudioStream)stream, (AudioStream)oldStream))
                        : stream.Type == MediaType.Subs
                        ? (args = new OpenSubtitlesStreamCompletedArgs((SubtitlesStream)stream, (SubtitlesStream)oldStream))
                        : (args = new OpenDataStreamCompletedArgs((DataStream)stream, (DataStream)oldStream));
                }
        }
        catch(Exception e)
        {
            return args = new StreamOpenedArgs(null, null, e.Message);
        }
        finally
        {
            if (stream.Type == MediaType.Video)
                OnOpenVideoStreamCompleted((OpenVideoStreamCompletedArgs)args);
            else if (stream.Type == MediaType.Audio)
                OnOpenAudioStreamCompleted((OpenAudioStreamCompletedArgs)args);
            else if (stream.Type == MediaType.Subs)
                OnOpenSubtitlesStreamCompleted((OpenSubtitlesStreamCompletedArgs)args);
            else
                OnOpenDataStreamCompleted((OpenDataStreamCompletedArgs)args);
        }
    }

    public string OpenSuggestedVideo(bool defaultAudio = false)
    {
        VideoStream stream;
        ExternalVideoStream extStream;
        string error = null;

        if (ClosedVideoStream != null)
        {
            Log.Debug("[Video] Found previously closed stream");

            extStream = ClosedVideoStream.Item1;
            if (extStream != null)
                return Open(extStream, false, ClosedVideoStream.Item2 >= 0 ? ClosedVideoStream.Item2 : -1).Error;

            stream = ClosedVideoStream.Item2 >= 0 ? (VideoStream)VideoDemuxer.AVStreamToStream[ClosedVideoStream.Item2] : null;
        }
        else
            SuggestVideo(out stream, out extStream, VideoDemuxer.VideoStreams);

        if (stream != null)
            error = Open(stream, defaultAudio).Error;
        else if (extStream != null)
            error = Open(extStream, defaultAudio).Error;
        else if (defaultAudio && Config.Audio.Enabled)
            error = OpenSuggestedAudio(); // We still need audio if no video exists

        return error;
    }
    public string OpenSuggestedAudio()
    {
        AudioStream stream = null;
        ExternalAudioStream extStream = null;
        string error = null;

        if (ClosedAudioStream != null)
        {
            Log.Debug("[Audio] Found previously closed stream");

            extStream = ClosedAudioStream.Item1;
            if (extStream != null)
                return Open(extStream, false, ClosedAudioStream.Item2 >= 0 ? ClosedAudioStream.Item2 : -1).Error;

            stream = ClosedAudioStream.Item2 >= 0 ? (AudioStream)VideoDemuxer.AVStreamToStream[ClosedAudioStream.Item2] : null;
        }
        else
            SuggestAudio(out stream, out extStream, VideoDemuxer.AudioStreams);

        if (stream != null)
            error = Open(stream).Error;
        else if (extStream != null)
            error = Open(extStream).Error;

        return error;
    }
    public void OpenSuggestedSubtitles()
    {
        long sessionId = OpenItemCounter;
        long revision = SubtitleSelectionRevision;

        try
        {
            // 先补齐本地候选，避免命中内嵌主字幕后漏掉外置副字幕。
            SearchLocalSubtitles();
            if (!CanAutomaticallySelectSubtitles(sessionId, revision))
                return;

            if (OpenPreferredSubtitlePair() && GetMissingSubtitlePreferences() == (null, null))
                return;
        }
        catch (Exception e)
        {
            Log.Debug($"OpenSuggestedSubtitles canceled? [{e.Message}]");
            return;
        }

        Task.Run(() =>
        {
            try
            {
                if (!CanAutomaticallySelectSubtitles(sessionId, revision))
                {
                    Log.Debug("OpenSuggestedSubtitles canceled");
                    return;
                }

                // 4. Search online if allowed (not async)
                SearchOnlineSubtitles();

                if (!CanAutomaticallySelectSubtitles(sessionId, revision))
                {
                    Log.Debug("OpenSuggestedSubtitles canceled");
                    return;
                }

                // 仅在未配置语言偏好时使用默认回退，明确偏好不匹配时留给用户选择。
                OpenPreferredSubtitlePair(allowFallback: true);
                NotifyMissingSubtitlePreferences(sessionId, revision);
            }
            catch (Exception e)
            {
                Log.Debug($"OpenSuggestedSubtitles canceled? [{e.Message}]");
            }
        });
    }

    private bool CanAutomaticallySelectSubtitles(long sessionId, long revision) =>
        sessionId == OpenItemCounter && revision == SubtitleSelectionRevision;

    private (Language Primary, Language Secondary) GetMissingSubtitlePreferences()
    {
        var (primary, secondary) = SuggestPreferredSubtitlePair(allowFallback: false);
        Language preferredPrimary = Config.Subtitles.PreferredPrimaryLanguage;
        Language preferredSecondary = Config.Subtitles.PreferredSecondaryLanguage;
        return (preferredPrimary != null && primary == null ? preferredPrimary : null,
            Config.Subtitles.Max > 1 && preferredSecondary != null &&
            preferredSecondary != preferredPrimary && secondary == null ? preferredSecondary : null);
    }

    private void NotifyMissingSubtitlePreferences(long sessionId, long revision)
    {
        if (!CanAutomaticallySelectSubtitles(sessionId, revision))
            return;
        var (primary, secondary) = GetMissingSubtitlePreferences();
        if (primary != null || secondary != null)
            PreferredSubtitlesUnavailable?.Invoke(this,
                new(sessionId, revision, Playlist.Selected, primary, secondary));
    }

    private (ISubtitlesStream Primary, ISubtitlesStream Secondary) SuggestPreferredSubtitlePair(bool allowFallback)
    {
        if (Playlist.Selected == null)
            return (null, null);

        Language primaryLanguage = Config.Subtitles.PreferredPrimaryLanguage;
        Language secondaryLanguage = Config.Subtitles.PreferredSecondaryLanguage;

        IEnumerable<SubtitlesStream> embedded = VideoDemuxer.SubtitlesStreamsAll;
        IEnumerable<ExternalSubtitlesStream> external = Playlist.Selected.ExternalSubtitlesStreamsAll
            .Where(stream => Config.Subtitles.OpenAutomaticSubs || !stream.Automatic)
            // 相似文件作为候选展示，只有高置信度本地匹配才参与自动加载。
            .Where(stream => stream.GetTag(nameof(OpenSubtitles)) is not LocalSubtitleCandidate candidate || candidate.Similarity >= .9);

        SubtitlesStream primary = primaryLanguage == null ? null : embedded.FirstOrDefault(stream => stream.Language == primaryLanguage);
        ExternalSubtitlesStream externalPrimary = primary == null
            ? external.FirstOrDefault(stream => stream.Language == primaryLanguage)
            : null;

        if (primaryLanguage == null && primary == null && externalPrimary == null && allowFallback)
            SuggestSubtitles(out primary, out externalPrimary);

        // 同一语言不重复加载到主、副轨。
        Language selectedPrimaryLanguage = primary?.Language ?? externalPrimary?.Language;
        Language secondaryChoice = secondaryLanguage == selectedPrimaryLanguage || secondaryLanguage == primaryLanguage || Config.Subtitles.Max < 2
            ? null
            : secondaryLanguage;
        SubtitlesStream secondary = secondaryChoice == null ? null : embedded.FirstOrDefault(stream => stream.Language == secondaryChoice);
        ExternalSubtitlesStream externalSecondary = secondaryChoice == null || secondary != null
            ? null
            : external.FirstOrDefault(stream => stream.Language == secondaryChoice);

        return ((ISubtitlesStream)primary ?? externalPrimary, (ISubtitlesStream)secondary ?? externalSecondary);
    }

    private bool OpenPreferredSubtitlePair(bool allowFallback = false)
    {
        var (primary, secondary) = SuggestPreferredSubtitlePair(allowFallback);
        if (primary == null)
            return false;

        try
        {
            SubtitlesSelectedHelper.CurIndex = 0;
            bool opened = primary is SubtitlesStream stream
                ? Open(stream).Success
                : Open((ExternalSubtitlesStream)primary).Success;
            if (!opened)
                return false;

            SubtitlesSelectedHelper.CurIndex = 1;
            if (secondary is SubtitlesStream secondaryStream)
                Open(secondaryStream);
            else if (secondary is ExternalSubtitlesStream externalSecondary)
                Open(externalSecondary);

            return true;
        }
        finally
        {
            // 打开失败时也恢复主轨，避免后续键盘操作落到副轨。
            SubtitlesSelectedHelper.CurIndex = 0;
        }
    }
    public string OpenSuggestedData()
    {
        DataStream stream;
        string error = null;

        SuggestData(out stream, VideoDemuxer.DataStreams);

        if (stream != null)
            error = Open(stream).Error;

        return error;
    }

    public string OpenDemuxerInput(Demuxer demuxer, DemuxerInput demuxerInput)
    {
        OpenedPlugin?.OnBuffering();

        string error = null;

        Dictionary<string, string> formatOpt = null;
        Dictionary<string, string> copied = null;

        try
        {
            // Set HTTP Config
            if (Playlist.InputType == InputType.Web)
            {
                formatOpt = Config.Demuxer.GetFormatOptPtr(demuxer.Type);
                copied = new Dictionary<string, string>();

                foreach (var opt in formatOpt)
                    copied.Add(opt.Key, opt.Value);

                if (demuxerInput.UserAgent != null)
                    formatOpt["user_agent"] = demuxerInput.UserAgent;

                if (demuxerInput.Referrer != null)
                    formatOpt["referer"] = demuxerInput.Referrer;

                if (demuxerInput.Cookies != null)
                    formatOpt["cookies"] = demuxerInput.Cookies;
                if (demuxerInput.CookiesRequireHttps)
                {
                    // FFmpeg 8 的 Cookie 处理不校验 Secure，禁止带凭据的请求降级到 HTTP。
                    const string secureProtocols = "https,tls,tcp,crypto,data";
                    formatOpt["protocol_whitelist"] = formatOpt.TryGetValue("protocol_whitelist", out var allowed)
                        ? string.Join(",", allowed.Split(',').Intersect(secureProtocols.Split(','))) : secureProtocols;
                }

                // this can cause issues
                //else if (!formatOpt.ContainsKey("referer") && Playlist.Url != null)
                //    formatOpt["referer"] = Playlist.Url;

                if (demuxerInput.HTTPHeaders != null)
                {
                    formatOpt["headers"] = "";
                    foreach(var header in demuxerInput.HTTPHeaders)
                        formatOpt["headers"] += header.Key + ": " + header.Value + "\r\n";
                }
            }

            // Open Demuxer Input
            if (demuxerInput.Url != null)
            {
                error = demuxer.Open(demuxerInput.Url);

                if (error != null && !string.IsNullOrEmpty(demuxerInput.UrlFallback))
                {
                    Log.Warn($"Fallback to {demuxerInput.UrlFallback}");
                    error = demuxer.Open(demuxerInput.UrlFallback);
                }
            }
            else if (demuxerInput.IOStream != null)
                error = demuxer.Open(demuxerInput.IOStream);

            return error;
        }
        finally
        {
            // Restore HTTP Config
            if (Playlist.InputType == InputType.Web)
            {
                formatOpt.Clear();
                foreach(var opt in copied)
                    formatOpt.Add(opt.Key, opt.Value);
            }

            OpenedPlugin?.OnBufferingCompleted();
        }
    }

    private void LoadPlaylistChapters()
    {
        if (VideoDemuxer.Disposed)
            return;

        if (Playlist.Selected != null && Playlist.Selected.Chapters.Count > 0 && VideoDemuxer.Chapters.Count == 0)
        {
            foreach (var chapter in Playlist.Selected.Chapters)
            {
                VideoDemuxer.Chapters.Add(chapter);
            }
        }
    }
    #endregion

    #region Close (Only For EnableDecoding)
    public void CloseAudio()
    {
        ClosedAudioStream = new Tuple<ExternalAudioStream, int>(Playlist.Selected.ExternalAudioStream, AudioStream != null ? AudioStream.StreamIndex : -1);

        if (Playlist.Selected.ExternalAudioStream != null)
        {
            Playlist.Selected.ExternalAudioStream.Enabled = false;
            Playlist.Selected.ExternalAudioStream = null;
        }

        AudioDecoder.Dispose(true);
    }
    public void CloseVideo()
    {
        ClosedVideoStream = new Tuple<ExternalVideoStream, int>(Playlist.Selected.ExternalVideoStream, VideoStream != null ? VideoStream.StreamIndex : -1);

        if (Playlist.Selected.ExternalVideoStream != null)
        {
            Playlist.Selected.ExternalVideoStream.Enabled = false;
            Playlist.Selected.ExternalVideoStream = null;
        }

        VideoDecoder.Dispose(true);
        VideoDecoder.Renderer?.ClearScreen();
    }
    public void CloseSubtitles(int subIndex)
    {
        if (Playlist.Selected.ExternalSubtitlesStreams[subIndex] != null)
        {
            Playlist.Selected.ExternalSubtitlesStreams[subIndex].Enabled = false;
            Playlist.Selected.ExternalSubtitlesStreams[subIndex] = null;
        }

        SubtitlesDecoders[subIndex].Dispose(true);
    }
    public void CloseData()
    {
        DataDecoder.Dispose(true);
    }
    #endregion
}
