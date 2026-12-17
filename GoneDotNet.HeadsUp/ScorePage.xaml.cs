namespace GoneDotNet.HeadsUp;

public partial class ScorePage : ContentPage
{
    public ScorePage()
    {
        this.InitializeComponent();
        this.Video.Loaded += (_, _) => EdgeToEdge(this.Video.Content);
    }


    // the player's own layout keeps clear of the notch and home bar, leaving black bars over the video -
    // the results grid already handles the safe area, so the video underneath can run to the edges
    static void EdgeToEdge(IView? view)
    {
        switch (view)
        {
            case Layout layout:
                layout.SafeAreaEdges = SafeAreaEdges.None;
                foreach (var child in layout.Children)
                    EdgeToEdge(child);
                break;

            case ContentView contentView:
                contentView.SafeAreaEdges = SafeAreaEdges.None;
                EdgeToEdge(contentView.Content);
                break;

            case Border border:
                border.SafeAreaEdges = SafeAreaEdges.None;
                EdgeToEdge(border.Content);
                break;
        }
    }
}
