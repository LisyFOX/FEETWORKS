namespace FEETWORKS
{
    // Use real playspace heights relative to each strap's neutral height.
    // World Y changes on stairs, with the stick, and when the player jumps.
    internal sealed class Walking
    {
        public bool Active { get; private set; }
        float restTime;

        public bool Update(bool both,float axis,float separation,float highestLift,float dt)
        {
            if (!both || highestLift>(Active ? .085f : .05f) || separation>(Active ? .48f : .40f))
            {
                Active=false;
                restTime=0;
                return false;
            }
            if (axis>(Active ? .12f : .22f))
            {
                Active=true;
                restTime=0;
            }
            else if (Active && (restTime+=dt)>=.12f) Active=false;
            return Active;
        }
    }
}
