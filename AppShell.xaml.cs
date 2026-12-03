namespace AppTimeTracker_Chronos_
{
    public partial class AppShell : Shell
    {
        public AppShell()
        {
            InitializeComponent();

            Routing.RegisterRoute("appdetail", typeof(AppDetailPage));
        }
    }
}
