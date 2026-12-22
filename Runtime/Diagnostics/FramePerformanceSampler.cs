using System;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Profiling;

namespace UPandaGF
{
    public readonly struct FramePerformanceReport
    {
        public readonly int Samples, GcSamples, GpuSamples;
        public readonly double MedianFrameMs, P95FrameMs, MaxFrameMs, P95GpuMs, MeanGcBytes;
        public readonly long PeakAllocatedMemoryBytes;

        internal FramePerformanceReport(double[] frames, int count, double[] gpu, int gpuCount,
            long allocated, int gcCount, long peak)
        {
            Samples = count;
            GpuSamples = gpuCount;
            GcSamples = gcCount;
            MedianFrameMs = Percentile(frames, count, 0.5);
            P95FrameMs = Percentile(frames, count, 0.95);
            MaxFrameMs = Percentile(frames, count, 1);
            P95GpuMs = Percentile(gpu, gpuCount, 0.95);
            MeanGcBytes = gcCount == 0 ? -1 : allocated / (double)gcCount;
            PeakAllocatedMemoryBytes = peak;
        }

        private static double Percentile(double[] sorted, int count, double ratio)
            => count == 0 ? -1 : sorted[(int)Math.Ceiling(count * ratio) - 1];
    }

    /// <summary>在主线程逐帧采样。窗口满后停止写入，使用结束时释放原生计数器。</summary>
    public sealed class FramePerformanceSampler : IDisposable
    {
        private readonly double[] frames;
        private readonly double[] gpu;
        private readonly FrameTiming[] timings;
        private ProfilerRecorder allocations;
        private int lastFrame = -1;
        private int count, gpuCount, gcCount;
        private long allocated, peak;
        private ulong lastGpuTimestamp;
        private bool disposed;

        public FramePerformanceSampler(int capacity = 240, bool captureGpu = false)
        {
            if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
            frames = new double[capacity];
            if (captureGpu && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                gpu = new double[capacity];
                timings = new FrameTiming[1];
            }
            allocations = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
        }

        /// <summary>同一帧只记录一次。GPU 结果可能延迟，未提供的读数不计入统计。</summary>
        public bool Sample()
        {
            if (disposed || count == frames.Length || lastFrame == Time.frameCount) return false;
            lastFrame = Time.frameCount;
            frames[count++] = Time.unscaledDeltaTime * 1000d;
            peak = Math.Max(peak, Profiler.GetTotalAllocatedMemoryLong());
            if (allocations.Valid && allocations.Count > 0)
            {
                allocated += allocations.LastValue;
                gcCount++;
            }
            if (timings != null)
            {
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, timings) > 0)
                {
#if UNITY_2022_2_OR_NEWER
                    ulong timestamp = timings[0].frameStartTimestamp;
#else
                    ulong timestamp = timings[0].cpuTimeFrameComplete;
#endif
                    RecordGpuTiming(gpu, timestamp, timings[0].gpuFrameTime);
                }
            }
            return true;
        }

        // 读取端可能连续多帧得到同一条延迟结果。没有时间戳的平台继续接受有效读数。
        private void RecordGpuTiming(double[] samples, ulong timestamp, double duration)
        {
            if (!(duration > 0) || double.IsInfinity(duration)) return;
            if (timestamp != 0 && timestamp == lastGpuTimestamp) return;
            lastGpuTimestamp = timestamp;
            samples[gpuCount++] = duration;
        }

        /// <summary>按最近秩法计算分位数。统计不依赖采样顺序，无需复制窗口。</summary>
        public FramePerformanceReport Snapshot()
        {
            Array.Sort(frames, 0, count);
            if (gpuCount > 0) Array.Sort(gpu, 0, gpuCount);
            return new FramePerformanceReport(frames, count, gpu, gpuCount, allocated, gcCount, peak);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (allocations.Valid) allocations.Dispose();
        }
    }
}
