namespace AeroScenery.Common
{
    public class GeoArea
    {
        public double NorthLatitude { get; set; }
        public double SouthLatitude { get; set; }
        public double EastLongitude { get; set; }
        public double WestLongitude { get; set; }

        public GeoArea()
        {

        }

        public GeoArea(double northLatitude, double southLatitude, double eastLongitude, double westLongitude)
        {
            NorthLatitude = northLatitude;
            SouthLatitude = southLatitude;
            EastLongitude = eastLongitude;
            WestLongitude = westLongitude;
        }
    }
}
