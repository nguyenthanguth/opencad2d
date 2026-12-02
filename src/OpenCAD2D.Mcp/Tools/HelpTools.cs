using System.ComponentModel;
using System.Linq;
using System.Text;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace OpenCAD2D.Mcp
{
    internal sealed partial class DrawingTools
    {
        [McpServerTool(Name = "help", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
        [Description(
            "The guide to this server, the one built into the exe you are talking to, so it is the guide of this version and needs no network. With no topic it lists the topics, one line each, as id and heading. With a topic id it gives that section of the guide as Markdown: the registering and safety rules, the tool tables, plans, placing annotation. Works with no drawing open and on a read-only server. The whole guide is also the resource opencad2d://guide, and each topic opencad2d://guide/<id>."
        )]
        public string Help(
            [Description(
                "A topic id from the list (registering-it, safety, the-tools ...); left out, the list of topics."
            )]
                string topic = null
        )
        {
            if (string.IsNullOrWhiteSpace(topic))
            {
                var list = new StringBuilder();
                list.Append("Topics of the OpenCAD2D MCP guide. Call help(topic=<id>) for one section.\n");

                foreach (GuideTopic item in McpGuide.Topics)
                {
                    list.Append(item.Id).Append(" \u2014 ").Append(item.Heading).Append('\n');
                }

                return list.ToString();
            }

            GuideTopic found = McpGuide.Find(topic);

            if (found == null)
            {
                throw new McpException(
                    "help has no topic '"
                        + topic.Trim()
                        + "'. The topics are: "
                        + string.Join(", ", McpGuide.Topics.Select(t => t.Id))
                        + "."
                );
            }

            return found.Markdown;
        }
    }
}
