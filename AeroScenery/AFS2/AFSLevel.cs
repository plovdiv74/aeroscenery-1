namespace AeroScenery.AFS2
{
    public class AFSLevel
    {
        public string Name { get; set; }
        public int Level { get; set; }

        public bool IsChecked { get; set; }

        public AFSLevel()
        {
            IsChecked = false;        
        }

        public AFSLevel(string name, int level)
        {
            Name = name;
            Level = level;
            IsChecked = false;
        }
    }
}
