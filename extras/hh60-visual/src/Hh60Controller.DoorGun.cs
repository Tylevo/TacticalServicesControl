namespace TscHh60Visual
{
    public sealed partial class Hh60Controller
    {
        internal const string NsvUtyosTemplate = "5cdeb229d7f00c000e7ce174";
        internal static bool DoorGunGameMixer => false;
        internal static float DoorGunSoundVolume => DoorGunFire.DefaultSoundVolume;
        internal static float DoorGunDistantVolume => DoorGunFire.DefaultDistantVolume;
        internal static DoorGunSettings DoorGun => DoorGunSettings.Default;
        internal static string DoorGunWeaponTemplate => NsvUtyosTemplate;
    }
}
