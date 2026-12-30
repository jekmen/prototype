#ifndef SPACEAI_DRIVE_DAMAGE_INCLUDED
#define SPACEAI_DRIVE_DAMAGE_INCLUDED

// Model-space nozzle centre and (1 + failure time), zero when operational.
float4 _Burns[3];

// Every triangle carries a constant signed slot. Positive = installed,
// negative = torn, zero = permanent structure. Reject before rasterization,
// including in the shadow caster and after rigid wreck animation.
float DriveFailure(float slot)
{
    float id = abs(slot);
    return id < .5 ? 0 : id < 1.5 ? _Burns[0].w : id < 2.5 ? _Burns[1].w : _Burns[2].w;
}

bool HideDrive(float slot, float failure)
{
    return (slot < -.5) != (failure > .5);
}
#endif
