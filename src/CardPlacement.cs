namespace PeripheralBattery;

// Window bounds are physical desktop coordinates. Only saved offsets are in DIP.
internal readonly record struct CardPlacement(int Anchor,int Minimum,int Maximum,double Scale)
{
    internal static CardPlacement Create(Rectangle bar,int width,double scale,Rectangle? ai)
    {
        int gap=(int)Math.Round(8*scale);
        int min=bar.Left+gap;
        int max=Math.Max(min,bar.Right-width-(int)Math.Round(96*scale));
        int anchor=bar.Left+(int)Math.Round(bar.Width*.16)-width-gap;
        if(ai is { } card && bar.Contains(card))
        {
            int before=card.Left-width-gap;
            int after=card.Right+gap;
            if(before>=min) anchor=before;
            else if(after<=max) anchor=after;
        }
        return new(anchor,min,max,scale);
    }

    internal int Left(int offset)=>(int)Math.Clamp(Anchor+Math.Round(offset*Scale),Minimum,Maximum);

    // A saved offset can be far beyond a smaller screen. Start a drag at the visible edge.
    internal int OffsetFor(int left)=>(int)Math.Round((Math.Clamp(left,Minimum,Maximum)-Anchor)/Scale);
}
