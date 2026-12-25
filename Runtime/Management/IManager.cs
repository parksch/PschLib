namespace PschLib.Management
{
    public interface IManager
    {
        void Initialize();

        /// <summary>Release resources even when Initialize only partially succeeded.</summary>
        void Shutdown();
    }
}
