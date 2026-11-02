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
        public int[] NominalKvpList;
        public int[] NominalmAList;
        public int[] NominalmAsList ;
        public int[] NominalmsList;
        public double[] MeasuredKvpList;
        public double[] MeasuredOutput;
        public double[] MeasuredOutputRate;
        public double[] MeasuredHVL;
        public double nominalSID;
        public double measuredSID;
        public double[] NominalAPCollimation;
        public double[] MeasuredCollimation;
        public double[] CollimationError; //AP -> LAT -> Total 
        public double[] LightfieldIntensity;
    }
    public  class Room{}
}