using System.Collections.Concurrent;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GraphicsDriverAssistant;

public enum DownloadState
{
    Queued,
    Downloading,
    Pausing,
    Paused,
    Failed,
    Canceled,
    Completed
}

public sealed class DownloadChunk
{
    public long Start { get; set; }
    public long EndExclusive { get; set; }
    public long Next { get; set; }
}

public sealed class DownloadTask
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Version { get; set; } = "";
    public string Type { get; set; } = "";
    public string Url { get; set; } = "";
    public string Referer { get; set; } = "";
    public string FilePath { get; set; } = "";
    public string SizeText { get; set; } = "";
    public long TotalBytes { get; set; }
    public long DownloadedBytes { get; set; }
    public DownloadState State { get; set; } = DownloadState.Queued;
    public string Error { get; set; } = "";
    public List<DownloadChunk> Chunks { get; set; } = new();

    [JsonIgnore] public double SpeedBps { get; set; }
    [JsonIgnore] public CancellationTokenSource? RunCts { get; set; }
    [JsonIgnore] public Task? RunTask { get; set; }
    [JsonIgnore] public string TempPath => FilePath + ".part";
    [JsonIgnore] public double Progress => TotalBytes > 0 ? Math.Clamp((double)DownloadedBytes / TotalBytes, 0, 1) : 0;
}

public sealed class DownloadManager : IDisposable
{
    private const int BufferSize = 81920;
    private readonly HttpClient _http;
    private readonly object _gate = new();
    private readonly object _saveGate = new();
    private readonly List<DownloadTask> _tasks = new();
    private readonly string _queueFile;
    private bool _shutdown;

    public int MaxConcurrent { get; private set; } = 2;
    public int ThreadsPerTask { get; private set; } = 4;
    public ConcurrentQueue<DownloadTask> Completed { get; } = new();

    public DownloadManager()
    {
        _http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
        _http.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "zh-CN,zh;q=0.9");
        Directory.CreateDirectory(AppSettings.AppDir);
        _queueFile = Path.Combine(AppSettings.AppDir, "queue.json");
    }

    public void ApplySettings(int maxConcurrent, int threadsPerTask)
    {
        lock (_gate)
        {
            MaxConcurrent = Math.Clamp(maxConcurrent, 1, 4);
            ThreadsPerTask = threadsPerTask is 1 or 2 or 4 or 8 ? threadsPerTask : 4;
        }
        Pump();
    }

    public List<DownloadTask> Snapshot()
    {
        lock (_gate) return _tasks.ToList();
    }

    public DownloadTask Enqueue(DriverEntry entry, string filePath, string referer)
    {
        DownloadTask task;
        lock (_gate)
        {
            var existing = _tasks.FirstOrDefault(t =>
                string.Equals(t.FilePath, filePath, StringComparison.OrdinalIgnoreCase));
            if (existing != null) return existing;

            task = new DownloadTask
            {
                Version = entry.Version,
                Type = entry.Type,
                Url = entry.Url,
                Referer = string.IsNullOrWhiteSpace(referer) ? "https://www.nvidia.cn/drivers/" : referer,
                FilePath = filePath,
                SizeText = entry.Size,
                State = DownloadState.Queued
            };
            _tasks.Add(task);
        }
        SaveQueueSafe();
        Pump();
        return task;
    }

    private void Pump()
    {
        while (true)
        {
            lock (_gate)
            {
                if (_shutdown) return;
                var running = _tasks.Count(t =>
                    t.State == DownloadState.Downloading || t.State == DownloadState.Pausing);
                if (running >= Math.Max(1, MaxConcurrent)) return;
                var start = _tasks.FirstOrDefault(t => t.State == DownloadState.Queued);
                if (start == null) return;
                start.State = DownloadState.Downloading;
                start.Error = "";
                var cts = new CancellationTokenSource();
                start.RunCts = cts;
                var task = start;
                task.RunTask = Task.Run(() => RunTaskAsync(task, cts.Token));
            }
        }
    }

    private async Task RunTaskAsync(DownloadTask task, CancellationToken ct)
    {
        try
        {
            if (task.TotalBytes <= 0 || task.Chunks.Count == 0)
            {
                await PrepareAsync(task, ct).ConfigureAwait(false);
            }
            await DownloadSegmentsAsync(task, ct).ConfigureAwait(false);
            FinishCompleted(task);
        }
        catch (OperationCanceledException)
        {
            lock (_gate)
            {
                if (task.State != DownloadState.Canceled) task.State = DownloadState.Paused;
            }
            SaveQueueSafe();
        }
        catch (Exception ex)
        {
            lock (_gate)
            {
                if (task.State == DownloadState.Pausing || (task.State == DownloadState.Downloading && _shutdown))
                {
                    task.State = DownloadState.Paused;
                }
                else if (task.State != DownloadState.Canceled && task.State != DownloadState.Completed)
                {
                    task.State = DownloadState.Failed;
                    task.Error = ex.Message;
                }
            }
            SaveQueueSafe();
        }
        finally
        {
            lock (_gate)
            {
                task.RunCts?.Dispose();
                task.RunCts = null;
                task.RunTask = null;
                if (task.State == DownloadState.Pausing) task.State = DownloadState.Paused;
            }
            Pump();
        }
    }

    private async Task PrepareAsync(DownloadTask task, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, task.Url);
        req.Headers.Referrer = new Uri(task.Referer);
        req.Headers.Range = new RangeHeaderValue(0, 0);
        using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();

        var total = resp.Content.Headers.ContentRange?.Length ?? resp.Content.Headers.ContentLength ?? 0;
        if (total <= 0) throw new InvalidOperationException("无法获取文件大小");

        var supportsRange = resp.StatusCode == HttpStatusCode.PartialContent &&
                            resp.Content.Headers.ContentRange != null;
        var threads = supportsRange ? Math.Clamp(ThreadsPerTask, 1, 8) : 1;
        var segCount = supportsRange
            ? Math.Min(threads, (int)Math.Max(1, total / (256 * 1024)))
            : 1;

        var chunks = new List<DownloadChunk>();
        var segLen = total / segCount;
        for (var i = 0; i < segCount; i++)
        {
            var start = i * segLen;
            var end = i == segCount - 1 ? total : (i + 1) * segLen;
            chunks.Add(new DownloadChunk { Start = start, EndExclusive = end, Next = start });
        }

        task.TotalBytes = total;
        task.Chunks = chunks;
        task.DownloadedBytes = 0;
        if (string.IsNullOrEmpty(task.SizeText)) task.SizeText = FormatSize(total);

        var dir = Path.GetDirectoryName(task.FilePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        using var fs = new FileStream(task.TempPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite,
            65536, FileOptions.Asynchronous);
        fs.SetLength(total);
    }

    private async Task DownloadSegmentsAsync(DownloadTask task, CancellationToken ct)
    {
        var dir = Path.GetDirectoryName(task.FilePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        await using var fs = new FileStream(task.TempPath, FileMode.OpenOrCreate, FileAccess.Write,
            FileShare.ReadWrite, 65536, FileOptions.Asynchronous);
        if (fs.Length != task.TotalBytes) fs.SetLength(task.TotalBytes);

        long done = 0;
        foreach (var c in task.Chunks)
        {
            c.EndExclusive = Math.Min(c.EndExclusive, task.TotalBytes);
            if (c.Next < c.Start) c.Next = c.Start;
            if (c.Next > c.EndExclusive) c.Next = c.EndExclusive;
            done += c.Next - c.Start;
        }
        lock (task) task.DownloadedBytes = done;

        var index = new int[1] { -1 };
        var workerCount = task.Chunks.Count <= 1
            ? 1
            : Math.Clamp(ThreadsPerTask, 1, Math.Min(8, task.Chunks.Count));
        var workers = new List<Task>(workerCount);
        for (var i = 0; i < workerCount; i++)
        {
            workers.Add(Task.Run(() => WorkerLoopAsync(task, fs, index, ct), ct));
        }
        await Task.WhenAll(workers).ConfigureAwait(false);
    }

    private async Task WorkerLoopAsync(DownloadTask task, FileStream fs, int[] index, CancellationToken ct)
    {
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var i = Interlocked.Increment(ref index[0]);
            if (i >= task.Chunks.Count) return;
            var chunk = task.Chunks[i];
            if (chunk.Next >= chunk.EndExclusive) continue;
            await DownloadChunkAsync(task, fs, chunk, ct).ConfigureAwait(false);
        }
    }

    private async Task DownloadChunkAsync(DownloadTask task, FileStream fs, DownloadChunk chunk, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, task.Url);
        req.Headers.Referrer = new Uri(task.Referer);
        req.Headers.Range = new RangeHeaderValue(chunk.Next, chunk.EndExclusive - 1);
        using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);

        if (resp.StatusCode == HttpStatusCode.OK)
        {
            if (task.Chunks.Count != 1 || chunk.Start != 0)
                throw new InvalidOperationException("服务器不支持分段下载");
            if (chunk.Next != 0)
            {
                var old = chunk.Next;
                lock (task)
                {
                    chunk.Next = 0;
                    task.DownloadedBytes -= old;
                }
            }
        }
        else if (resp.StatusCode != HttpStatusCode.PartialContent)
        {
            resp.EnsureSuccessStatusCode();
            throw new IOException($"下载失败（HTTP {(int)resp.StatusCode}）");
        }
        else
        {
            var cr = resp.Content.Headers.ContentRange;
            if (cr?.From is long from && from != chunk.Next)
                throw new IOException("服务器返回的下载范围不一致");
        }

        await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        var buffer = new byte[BufferSize];
        var pos = chunk.Next;
        while (pos < chunk.EndExclusive)
        {
            ct.ThrowIfCancellationRequested();
            var want = (int)Math.Min(buffer.Length, chunk.EndExclusive - pos);
            var n = await stream.ReadAsync(buffer.AsMemory(0, want), ct).ConfigureAwait(false);
            if (n <= 0) break;
            await RandomAccess.WriteAsync(fs.SafeFileHandle, buffer.AsMemory(0, n), pos, ct).ConfigureAwait(false);
            pos += n;
            lock (task)
            {
                chunk.Next = pos;
                task.DownloadedBytes += n;
            }
        }
        if (pos < chunk.EndExclusive) throw new IOException("下载连接提前关闭，文件未下载完整");
    }

    private void FinishCompleted(DownloadTask task)
    {
        lock (_gate)
        {
            if (task.State == DownloadState.Canceled) return;
        }
        try
        {
            if (File.Exists(task.FilePath)) File.Delete(task.FilePath);
            File.Move(task.TempPath, task.FilePath);
        }
        catch (Exception ex)
        {
            lock (_gate)
            {
                if (task.State != DownloadState.Canceled)
                {
                    task.State = DownloadState.Failed;
                    task.Error = "保存文件失败：" + ex.Message;
                }
            }
            return;
        }

        lock (_gate)
        {
            task.State = DownloadState.Completed;
            task.DownloadedBytes = task.TotalBytes;
            _tasks.Remove(task);
        }
        Completed.Enqueue(task);
        SaveQueueSafe();
    }

    public async Task PauseAsync(DownloadTask task)
    {
        Task? run = null;
        lock (_gate)
        {
            if (task.State == DownloadState.Downloading)
            {
                task.State = DownloadState.Pausing;
                task.RunCts?.Cancel();
                run = task.RunTask;
            }
            else if (task.State == DownloadState.Queued)
            {
                task.State = DownloadState.Paused;
            }
            else
            {
                return;
            }
        }
        if (run != null)
        {
            try
            {
                await run.ConfigureAwait(false);
            }
            catch
            {
            }
        }
        lock (_gate)
        {
            if (task.State == DownloadState.Pausing) task.State = DownloadState.Paused;
        }
        SaveQueueSafe();
        Pump();
    }

    public void Resume(DownloadTask task)
    {
        lock (_gate)
        {
            if (task.State is DownloadState.Paused or DownloadState.Failed)
            {
                task.State = DownloadState.Queued;
                task.Error = "";
            }
        }
        Pump();
    }

    public async Task CancelAsync(DownloadTask task)
    {
        Task? run = null;
        lock (_gate)
        {
            if (task.State == DownloadState.Completed) return;
            task.State = DownloadState.Canceled;
            task.RunCts?.Cancel();
            run = task.RunTask;
        }
        if (run != null)
        {
            try
            {
                await run.ConfigureAwait(false);
            }
            catch
            {
            }
        }
        TryDelete(task.TempPath);
        lock (_gate) _tasks.Remove(task);
        SaveQueueSafe();
        Pump();
    }

    public void LoadPersistedQueue()
    {
        try
        {
            if (!File.Exists(_queueFile)) return;
            var list = JsonSerializer.Deserialize<List<DownloadTask>>(File.ReadAllText(_queueFile));
            if (list == null) return;
            lock (_gate)
            {
                foreach (var t in list)
                {
                    if (t.State is DownloadState.Completed or DownloadState.Canceled) continue;
                    if (string.IsNullOrEmpty(t.FilePath) || !File.Exists(t.TempPath)) continue;
                    t.State = DownloadState.Paused;
                    t.Error = "";
                    t.SpeedBps = 0;
                    t.RunCts = null;
                    t.RunTask = null;
                    _tasks.Add(t);
                }
            }
            SaveQueueSafe();
        }
        catch
        {
        }
    }

    public void Shutdown(bool keepFiles)
    {
        lock (_gate) _shutdown = true;

        Task[] runs;
        lock (_gate)
        {
            foreach (var t in _tasks)
            {
                if (t.State is DownloadState.Downloading or DownloadState.Pausing) t.RunCts?.Cancel();
            }
            runs = _tasks.Where(t => t.RunTask != null).Select(t => t.RunTask!).ToArray();
        }
        if (runs.Length > 0)
        {
            try
            {
                Task.WaitAll(runs, 5000);
            }
            catch
            {
            }
        }

        if (keepFiles)
        {
            lock (_gate)
            {
                foreach (var t in _tasks)
                {
                    if (t.State is DownloadState.Downloading or DownloadState.Pausing)
                        t.State = DownloadState.Paused;
                }
            }
            SaveQueueCore();
        }
        else
        {
            List<DownloadTask> all;
            lock (_gate)
            {
                all = _tasks.ToList();
                _tasks.Clear();
            }
            foreach (var t in all) TryDelete(t.TempPath);
            SaveQueueCore();
        }
    }

    private void SaveQueueSafe()
    {
        lock (_gate)
        {
            if (_shutdown) return;
        }
        SaveQueueCore();
    }

    private void SaveQueueCore()
    {
        lock (_saveGate)
        {
            try
            {
                List<DownloadTask> list;
                lock (_gate)
                {
                    list = _tasks.Where(t => t.State is DownloadState.Queued or DownloadState.Downloading
                        or DownloadState.Pausing or DownloadState.Paused or DownloadState.Failed).ToList();
                }
                if (list.Count == 0)
                {
                    if (File.Exists(_queueFile)) File.Delete(_queueFile);
                    return;
                }
                var json = JsonSerializer.Serialize(list);
                var tmp = _queueFile + ".tmp";
                File.WriteAllText(tmp, json);
                File.Move(tmp, _queueFile, true);
            }
            catch
            {
            }
        }
    }

    public static string FormatSize(long bytes)
    {
        if (bytes <= 0) return "";
        if (bytes >= 1L << 30) return (bytes / (double)(1L << 30)).ToString("F2") + " GB";
        return (bytes / (double)(1L << 20)).ToString("F2") + " MB";
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch
        {
        }
    }

    public void Dispose()
    {
        _http.Dispose();
    }
}
