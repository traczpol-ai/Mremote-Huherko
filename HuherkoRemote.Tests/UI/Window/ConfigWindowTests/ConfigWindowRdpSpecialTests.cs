using System.Threading;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Connection.Protocol.RDP;
using NUnit.Framework;

namespace HuherkoRemote.Tests.UI.Window.ConfigWindowTests
{
    [Apartment(ApartmentState.STA)]
    public class ConfigWindowRdpSpecialTests : ConfigWindowSpecialTestsBase
    {
        protected override ProtocolType Protocol => ProtocolType.RDP;

        [Test]
        public void PropertyShownWhenActive_RdpMinutesToIdleTimeout()
        {
            ConnectionInfo.RDPMinutesToIdleTimeout = 1;
            ExpectedPropertyList.Add(nameof(HuherkoRemote.Connection.ConnectionInfo.RDPAlertIdleTimeout));

            RunVerification();
        }

        [TestCase(RDGatewayUsageMethod.Always)]
        [TestCase(RDGatewayUsageMethod.Detect)]
        public void RdGatewayPropertiesShown_WhenRdGatewayUsageMethodIsNotNever(RDGatewayUsageMethod gatewayUsageMethod)
        {
            ConnectionInfo.RDGatewayUsageMethod = gatewayUsageMethod;
            ConnectionInfo.RDGatewayUseConnectionCredentials = RDGatewayUseConnectionCredentials.Yes;
            ExpectedPropertyList.AddRange(new[]
            {
                nameof(HuherkoRemote.Connection.ConnectionInfo.RDGatewayHostname),
                nameof(HuherkoRemote.Connection.ConnectionInfo.RDGatewayUseConnectionCredentials),
            });
            ExpectedPropertyList.Remove(nameof(HuherkoRemote.Connection.ConnectionInfo.RDGatewayUserViaAPI));
            ExpectedPropertyList.Remove(nameof(HuherkoRemote.Connection.ConnectionInfo.RDGatewayExternalCredentialProvider));
            
            RunVerification();
        }

        [TestCase(RDGatewayUseConnectionCredentials.No)]
        [TestCase(RDGatewayUseConnectionCredentials.SmartCard)]
        public void RdGatewayPropertiesShown_WhenRDGatewayUseConnectionCredentialsIsNotYes(RDGatewayUseConnectionCredentials useConnectionCredentials)
        {
            ConnectionInfo.RDGatewayUsageMethod = RDGatewayUsageMethod.Always;
            ConnectionInfo.RDGatewayUseConnectionCredentials = useConnectionCredentials;
            switch (useConnectionCredentials)
            {
                case RDGatewayUseConnectionCredentials.No:
                    ExpectedPropertyList.AddRange(new[]
                    {
                        nameof(HuherkoRemote.Connection.ConnectionInfo.RDGatewayHostname),
                        nameof(HuherkoRemote.Connection.ConnectionInfo.RDGatewayUsername),
                        nameof(HuherkoRemote.Connection.ConnectionInfo.RDGatewayPassword),
                        nameof(HuherkoRemote.Connection.ConnectionInfo.RDGatewayDomain),
                        nameof(HuherkoRemote.Connection.ConnectionInfo.RDGatewayUseConnectionCredentials)
                    });
                    break;
                case RDGatewayUseConnectionCredentials.SmartCard:
                    ExpectedPropertyList.AddRange(new[]
                    {
                        nameof(HuherkoRemote.Connection.ConnectionInfo.RDGatewayHostname),
                        nameof(HuherkoRemote.Connection.ConnectionInfo.RDGatewayUseConnectionCredentials)
                    });
                    ExpectedPropertyList.Remove(nameof(HuherkoRemote.Connection.ConnectionInfo.RDGatewayUserViaAPI));
                    ExpectedPropertyList.Remove(nameof(HuherkoRemote.Connection.ConnectionInfo.RDGatewayExternalCredentialProvider));
                    break;
            }

            RunVerification();
        }

        [Test]
        public void SoundQualityPropertyShown_WhenRdpSoundsSetToBringToThisComputer()
        {
            ConnectionInfo.RedirectSound = RDPSounds.BringToThisComputer;
            ExpectedPropertyList.Add(nameof(HuherkoRemote.Connection.ConnectionInfo.SoundQuality));

            RunVerification();
        }

        [TestCase(RDPResolutions.FitToWindow)]
        [TestCase(RDPResolutions.Fullscreen)]
        public void AutomaticResizePropertyShown_WhenResolutionIsDynamic(RDPResolutions resolution)
        {
            ConnectionInfo.Resolution = resolution;
            ExpectedPropertyList.Add(nameof(HuherkoRemote.Connection.ConnectionInfo.AutomaticResize));

            RunVerification();
        }

        [Test]
        public void AutomaticResizePropertyHidden_WhenResolutionIsSmartSize()
        {
            ConnectionInfo.Resolution = RDPResolutions.SmartSize;
            ExpectedPropertyList.Remove(nameof(HuherkoRemote.Connection.ConnectionInfo.AutomaticResize));

            RunVerification();
        }
    }
}
