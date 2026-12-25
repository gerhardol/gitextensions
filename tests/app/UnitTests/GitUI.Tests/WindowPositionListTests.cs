using GitUI;

namespace GitUITests;

public sealed class WindowPositionListTests
{
    [Test]
    public void Load_and_Save_should_roundtrip_window_positions()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"ge_winpos_test_{Guid.NewGuid():N}.xml");
        try
        {
            WindowPositionList list = WindowPositionList.TestAccessor.LoadFrom(tempFile);
            list.AddOrUpdate(new WindowPosition(new Rectangle(245, 120, 1872, 1217), 192, FormWindowState.Normal, "FormBrowse"));
            list.AddOrUpdate(new WindowPosition(new Rectangle(10, 20, 800, 600), 96, FormWindowState.Maximized, "FormCommit"));
            list.GetTestAccessor().SaveTo(tempFile);

            WindowPositionList loaded = WindowPositionList.TestAccessor.LoadFrom(tempFile);
            loaded.WindowPositions.Should().HaveCount(2);

            WindowPosition? browse = loaded.Get("FormBrowse");
            browse.Should().NotBeNull();
            browse!.Rect.Should().Be(new Rectangle(245, 120, 1872, 1217));
            browse.DeviceDpi.Should().Be(192);
            browse.State.Should().Be(FormWindowState.Normal);

            WindowPosition? commit = loaded.Get("FormCommit");
            commit.Should().NotBeNull();
            commit!.Rect.Should().Be(new Rectangle(10, 20, 800, 600));
            commit.DeviceDpi.Should().Be(96);
            commit.State.Should().Be(FormWindowState.Maximized);
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }
}
