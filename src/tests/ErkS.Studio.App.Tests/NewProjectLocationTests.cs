using System.Windows;
using System.Windows.Controls;

namespace ErkS.Studio.App.Tests;

/// <summary>Where a new project is kept is a person's own decision: nothing is chosen for them.</summary>
[Collection("windows")] // real WPF windows, each on its own thread: one at a time
public sealed class NewProjectLocationTests
{
    [Fact]
    public void NOTHINGIsPreselectedAndCREATEWaitsForTheChoice() => OnStaThread(() =>
    {
        var dialog = new NewProjectDialog([]);
        RadioButton[] places = Places(dialog);
        Button create = Create(dialog);
        Assert.Equal(2, places.Length);
        Assert.DoesNotContain(places, place => place.IsChecked == true);
        Assert.Null(dialog.Location);
        Assert.False(create.IsEnabled);

        places[0].IsChecked = true;
        Assert.Equal(ProjectStorage.ThisComputer, dialog.Location);
        Assert.True(create.IsEnabled);

        // The cloud needs an organisation to create under; with none there is nothing to create.
        places[1].IsChecked = true;
        Assert.Equal(ProjectStorage.Cloud, dialog.Location);
        Assert.False(create.IsEnabled);
    });

    [Fact]
    public void WITHOUTTheCloudOnlyThisComputerCanBeChosen() => OnStaThread(() =>
    {
        var dialog = new NewProjectDialog([], cloudRefusal: "Нэвтрээгүй байна");
        RadioButton[] places = Places(dialog);
        Assert.True(places[0].IsEnabled);
        Assert.False(places[1].IsEnabled);
        Assert.Null(dialog.Location); // still asked, not assumed
    });

    private static RadioButton[] Places(DependencyObject root) =>
        Logical(root).OfType<RadioButton>().Where(place => place.GroupName == "project-location").ToArray();

    private static Button Create(DependencyObject root) => Logical(root).OfType<Button>().Single(button => button.IsDefault);

    private static IEnumerable<DependencyObject> Logical(DependencyObject parent)
    {
        foreach (DependencyObject child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
        {
            yield return child;
            foreach (DependencyObject inner in Logical(child))
                yield return inner;
        }
    }

    private static void OnStaThread(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
