using System;
using Skyline.AppInstaller;
using Skyline.DataMiner.Automation;
using Skyline.DataMiner.Core.DataMinerSystem.Automation;
using Skyline.DataMiner.Net.AppPackages;
using System.Linq;
using Skyline.DataMiner.Analytics.Rad;
using Skyline.DataMiner.Analytics.DataTypes;
using System.Collections.Generic;
using System.Threading;
using Skyline.DataMiner.Net.Messages.ServiceTemplates;
/// <summary>
/// DataMiner Script Class.
/// </summary>
internal class Script
{

    public const string TOTALOUTPUTPOWER = "Tx Amplifier Output Power";
    public const string OUTPUTPOWERPA1 = "PA1 Output Power";
    public const string OUTPUTPOWERPA2 = "PA2 Output Power";
    public const string OUTPUTPOWERPA3 = "PA3 Output Power";

    /// <summary>
    /// The script entry point.
    /// </summary>
    /// <param name="engine">Provides access to the Automation engine.</param>
    /// <param name="context">Provides access to the installation context.</param>
    [AutomationEntryPoint(AutomationEntryPointType.Types.InstallAppPackage)]
    public void Install(IEngine engine, AppInstallContext context)
    {
        try
        {
            engine.Timeout = new TimeSpan(0, 10, 0);
            engine.GenerateInformation("Starting installation");
            var installer = new AppInstaller(Engine.SLNetRaw, context);
            installer.InstallDefaultContent();
            string groupName = "DAB Fleet";
            var dms = engine.GetDms();

            var subgroupInfos = dms.GetElements()
                .Where(e => e.Name.StartsWith("RAD - Commtia LON "))
                .Select(e => new RADSubgroupInfo(e.Name, new List<RADParameter>()
                {
                    new RADParameter(new ParameterKey(e.DmsElementId.AgentId, e.DmsElementId.ElementId, 2243, "PA1"),OUTPUTPOWERPA1),
                    new RADParameter(new ParameterKey(e.DmsElementId.AgentId, e.DmsElementId.ElementId, 2243, "PA2"), OUTPUTPOWERPA2),
                    new RADParameter(new ParameterKey(e.DmsElementId.AgentId, e.DmsElementId.ElementId, 2243, "PA3"), OUTPUTPOWERPA3),
                    new RADParameter(new ParameterKey(e.DmsElementId.AgentId, e.DmsElementId.ElementId, 1022), TOTALOUTPUTPOWER),
                }))
                .ToList();

            if (!subgroupInfos.Any())
            {
                engine.ExitFail("No elements found matching 'RAD - Commtia LON ' prefix.");
                return;
            }

            var groupInfo = new RADGroupInfo(groupName, subgroupInfos, false);
            var request = new AddRADParameterGroupMessage(groupInfo);
            try
            {
                engine.SendSLNetMessage(request);
            }
            catch (Exception e)
            {
                engine.GenerateInformation($"Unable to create RAD group: {e.Message}");
                engine.ExitFail("Can not create rad group");
            }

            engine.GenerateInformation("Sleeping to give STAAS and Analytics some time");
            Thread.Sleep(90000);

            foreach (var subgroupInfo in subgroupInfos)
            {
                var getRadDataMessage = new GetRADDataMessage(groupName, subgroupInfo.Name, DateTime.Now.AddHours(-3), DateTime.Now);
                var getRadDataResponseMessage = engine.SendSLNetSingleResponseMessage(getRadDataMessage) as GetRADDataResponseMessage;

                if (getRadDataResponseMessage == null)
                {
                    engine.ExitFail($"Failed to get RAD data response for subgroup '{subgroupInfo.Name}'.")
;
                    return;
                }

                if (getRadDataResponseMessage.DataPoints == null || !getRadDataResponseMessage.DataPoints.Any())
                {
                    engine.ExitFail($"No data points returned for subgroup '{subgroupInfo.Name}'.")
;
                    return;
                }

                var lastDataPoint = getRadDataResponseMessage.DataPoints.Last();
                if (lastDataPoint.AnomalyScore <= 0)
                {
                    engine.ExitFail($"AnomalyScore for subgroup '{subgroupInfo.Name}' must be greater than 0. Actual: {lastDataPoint.AnomalyScore}")
;
                    return;
                }

                engine.GenerateInformation($"Subgroup '{subgroupInfo.Name}' validated successfully. AnomalyScore: {lastDataPoint.AnomalyScore}");
            }

            engine.GenerateInformation("All subgroups validated successfully.");
        }
        catch (Exception e)
        {
            engine.ExitFail($"Exception encountered during installation: {e}");
        }
    }
}