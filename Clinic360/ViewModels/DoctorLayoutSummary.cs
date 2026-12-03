namespace Clinic360.ViewModels
{
    /// <summary>Everything the doctor layout needs, loaded in a single query.</summary>
    public record DoctorLayoutSummary(string DisplayName, int Total, int Completed, int Unread)
    {
        public int Remaining => Total - Completed;
    }
}