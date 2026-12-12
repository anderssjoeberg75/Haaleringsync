using System;
using System.Collections.Generic;

namespace HaaleSync
{
    public class DeviceInfoData
    {
        public string Name { get; set; }
        public string MacAddress { get; set; }
        public string HardwareRevision { get; set; }
        public string FirmwareRevision { get; set; }
        public string CapabilitiesVersion { get; set; }
        public string SystemId { get; set; }
        public string SerialNumber { get; set; }
    }

    public class BatteryData
    {
        public int Percent { get; set; }
        public bool Charging { get; set; }
        public string MeasuredAt { get; set; }
    }

    public class RingSettingsData
    {
        public bool HeartRateEnabled { get; set; }
        public int HeartRateIntervalMin { get; set; }
        public bool SpO2Enabled { get; set; }
        public int SpO2IntervalMin { get; set; }
        public bool StressEnabled { get; set; }
        public bool HrvEnabled { get; set; }
        public string RawHrSettings { get; set; }
        public string RawSpO2Settings { get; set; }
        public string RawStressSettings { get; set; }
        public string RawHrvSettings { get; set; }
        public string RawPreferences { get; set; }
    }

    public class MetricSample
    {
        public string Timestamp { get; set; }
        public string Date { get; set; }
        public string Time { get; set; }
        public double Value { get; set; }
        public int RawValue { get; set; }
    }

    public class StepInterval
    {
        public string Timestamp { get; set; }
        public string Date { get; set; }
        public string Time { get; set; }
        public int TimeIndex { get; set; }
        public int Steps { get; set; }
        public double Calories { get; set; }
        public int DistanceMeters { get; set; }
    }

    public class SleepSegment
    {
        public string Stage { get; set; }
        public int StageCode { get; set; }
        public int DurationMinutes { get; set; }
    }

    public class SleepNight
    {
        public string Date { get; set; }
        public int DaysAgo { get; set; }
        public int TotalMinutes { get; set; }
        public int DeepMinutes { get; set; }
        public int LightMinutes { get; set; }
        public int RemMinutes { get; set; }
        public int AwakeMinutes { get; set; }
        public string Bedtime { get; set; }
        public string WakeTime { get; set; }
        public List<SleepSegment> Segments { get; set; }
        public string RawHex { get; set; }
    }

    public class SyncDatabase
    {
        public string LastSyncedAt { get; set; }
        public DeviceInfoData Device { get; set; }
        public BatteryData Battery { get; set; }
        public RingSettingsData Settings { get; set; }
        public Dictionary<string, MetricSample> HeartRate { get; set; }
        public Dictionary<string, MetricSample> Stress { get; set; }
        public Dictionary<string, MetricSample> Hrv { get; set; }
        public Dictionary<string, MetricSample> SkinTemperature { get; set; }
        public Dictionary<string, MetricSample> SpO2 { get; set; }
        public Dictionary<string, StepInterval> Steps { get; set; }
        public Dictionary<string, SleepNight> Sleep { get; set; }

        public SyncDatabase()
        {
            Device = new DeviceInfoData();
            Battery = new BatteryData();
            Settings = new RingSettingsData();
            HeartRate = new Dictionary<string, MetricSample>();
            Stress = new Dictionary<string, MetricSample>();
            Hrv = new Dictionary<string, MetricSample>();
            SkinTemperature = new Dictionary<string, MetricSample>();
            SpO2 = new Dictionary<string, MetricSample>();
            Steps = new Dictionary<string, StepInterval>();
            Sleep = new Dictionary<string, SleepNight>();
        }
    }
}
