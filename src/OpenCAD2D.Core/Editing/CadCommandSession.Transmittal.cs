using OpenCAD2D.SheetSets;

namespace OpenCAD2D
{
    public sealed partial class CadCommandSession
    {
        private CadTransmittalSetups _transmittalSetups = new CadTransmittalSetups();

        /// <summary>Gets or sets the transmittal setups ETRANSMIT offers; a host shares those of its settings among its sessions.</summary>
        public CadTransmittalSetups TransmittalSetups
        {
            get => _transmittalSetups;
            set => _transmittalSetups = value ?? new CadTransmittalSetups();
        }
    }
}
