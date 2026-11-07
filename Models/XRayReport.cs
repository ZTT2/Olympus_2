using System;

namespace Olympus_2.Models;

public class XRayReport
{
    public class Portable
    {
        public int ReportID;
        public int UnitID;
        public DateTime ReportDate;
        public DateTime MeasurementDate;
        public int[] NominalKvpList = Array.Empty<int>();
        public int[] NominalmAList = Array.Empty<int>();
        public int[] NominalmAsList = Array.Empty<int>();
        public int[] NominalmsList = Array.Empty<int>();
        public double[] MeasuredKvpList = Array.Empty<double>();
        public double[] MeasuredOutput = Array.Empty<double>();
        public double[] MeasuredOutputRate = Array.Empty<double>();
        public double[] MeasuredHVL = Array.Empty<double>();
        public double nominalSID;
        public double measuredSID;
        public double[] NominalAPCollimation = Array.Empty<double>();
        public double[] MeasuredCollimation = Array.Empty<double>();
        public double[] CollimationError = Array.Empty<double>(); //AP -> LAT -> Total 
        public double[] LightfieldIntensity = Array.Empty<double>();
    }
    public  class Room{}
}