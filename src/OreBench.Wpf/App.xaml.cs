using System.Windows;
using Reactive.Bindings;
using Reactive.Bindings.Schedulers;

namespace OreBench.Wpf
{
	public partial class App : Application
	{
		protected override void OnStartup(StartupEventArgs e)
		{
			base.OnStartup(e);
			ReactivePropertyScheduler.SetDefault(new ReactivePropertyWpfScheduler(Dispatcher));

			var viewModel = new MainViewModel(TimeSpan.FromMinutes(1));
			var window = new MainWindow { DataContext = viewModel };
			window.Closed += (_, _) => viewModel.Dispose();
			window.Show();
		}
	}
}
