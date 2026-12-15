using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using Rpms.Application.Common;
using Rpms.Application.Proposals;
using XmlSchemaValidationException = Rpms.Application.Common.XmlSchemaValidationException;

namespace Rpms.Infrastructure.Xml;

/// <summary>
/// proposal_metadata.xsd, embedded in this assembly and compiled once (register as a singleton).
/// DTDs and external resources are disabled, so XXE and entity-expansion attacks cannot work (SRS 4.3).
/// </summary>
public sealed class ProposalXml : IProposalXml
{
    private static readonly XNamespace Ns = "http://rpms.edu.vn/schema/proposal";

    private readonly XmlSchemaSet _schemas = LoadSchemas();

    public ProposalXmlData Read(Stream xml)
    {
        using var buffer = new MemoryStream();
        xml.CopyTo(buffer);

        var errors = Validate(buffer.ToArray());
        if (errors.Count > 0)
        {
            throw new XmlSchemaValidationException(errors);
        }

        buffer.Position = 0;
        using var reader = XmlReader.Create(buffer, SecureSettings());
        var root = XDocument.Load(reader).Root!;
        var investigators = root.Element(Ns + "Investigators")!;
        var budget = root.Element(Ns + "Budget")!;

        return new ProposalXmlData(
            (string)root.Attribute("callCode")!,
            Value(root, "Title"),
            Value(root, "Field"),
            Investigator(investigators.Element(Ns + "PrincipalInvestigator")!),
            investigators.Elements(Ns + "CoInvestigator").Select(Investigator).ToList(),
            XmlConvert.ToInt32(Value(root, "Duration")),
            (string)budget.Attribute("currency")!,
            Money(budget, "TotalAmount"),
            budget.Elements(Ns + "Item").Select(i => new ProposalXmlItem(Value(i, "Category"), Money(i, "Amount"))).ToList(),
            root.Element(Ns + "Keywords")!.Elements(Ns + "Keyword").Select(k => k.Value.Trim()).ToList(),
            root.Element(Ns + "Milestones")!.Elements(Ns + "Milestone")
                .Select(m => new ProposalXmlMilestone(Value(m, "Code"), Value(m, "Title"), XmlConvert.ToInt32(Value(m, "TargetMonth"))))
                .ToList());
    }

    public byte[] Write(ProposalXmlData data)
    {
        var document = new XDocument(
            new XElement(Ns + "ResearchProposal",
                new XAttribute("callCode", data.CallCode),
                new XElement(Ns + "Title", data.Title),
                new XElement(Ns + "Field", data.Field),
                new XElement(Ns + "Investigators",
                    Investigator("PrincipalInvestigator", data.PrincipalInvestigator),
                    data.CoInvestigators.Select(i => Investigator("CoInvestigator", i))),
                new XElement(Ns + "Duration", data.Duration),
                new XElement(Ns + "Budget",
                    new XAttribute("currency", data.Currency),
                    new XElement(Ns + "TotalAmount", Money(data.TotalAmount)),
                    data.Items.Select(i => new XElement(Ns + "Item",
                        new XElement(Ns + "Category", i.Category),
                        new XElement(Ns + "Amount", Money(i.Amount))))),
                new XElement(Ns + "Keywords", data.Keywords.Select(k => new XElement(Ns + "Keyword", k))),
                new XElement(Ns + "Milestones", data.Milestones.Select(m => new XElement(Ns + "Milestone",
                    new XElement(Ns + "Code", m.Code),
                    new XElement(Ns + "Title", m.Title),
                    new XElement(Ns + "TargetMonth", m.TargetMonth))))));

        using var buffer = new MemoryStream();
        using (var writer = XmlWriter.Create(buffer, new XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false) }))
        {
            document.Save(writer);
        }

        var bytes = buffer.ToArray();
        var errors = Validate(bytes);
        if (errors.Count > 0)
        {
            // Stored data that breaks the schema is a server fault: 500 and a log entry, never a wrong file.
            throw new InvalidOperationException(
                "The exported proposal does not conform to proposal_metadata.xsd: " + string.Join(" | ", errors.Select(e => e.Message)));
        }

        return bytes;
    }

    private List<XmlValidationError> Validate(byte[] xml)
    {
        var errors = new List<XmlValidationError>();
        var settings = SecureSettings();
        settings.ValidationType = ValidationType.Schema;
        settings.Schemas = _schemas;
        // Warnings matter too: a wrong root element or namespace only raises a warning ("no schema information").
        settings.ValidationFlags |= XmlSchemaValidationFlags.ReportValidationWarnings;
        settings.ValidationEventHandler += (_, e) =>
            errors.Add(new XmlValidationError(e.Exception.LineNumber, e.Exception.LinePosition, e.Message));

        try
        {
            using var reader = XmlReader.Create(new MemoryStream(xml), settings);
            while (reader.Read())
            {
            }
        }
        catch (XmlException ex)
        {
            errors.Add(new XmlValidationError(ex.LineNumber, ex.LinePosition, ex.Message));
        }

        return errors;
    }

    private static XmlReaderSettings SecureSettings() => new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
    };

    private static XmlSchemaSet LoadSchemas()
    {
        using var stream = typeof(ProposalXml).Assembly.GetManifestResourceStream("proposal_metadata.xsd")
            ?? throw new InvalidOperationException("The embedded proposal_metadata.xsd is missing.");
        using var reader = XmlReader.Create(stream, SecureSettings());
        var schemas = new XmlSchemaSet { XmlResolver = null };
        schemas.Add(null, reader);
        schemas.Compile();
        return schemas;
    }

    private static string Value(XElement parent, string name) => parent.Element(Ns + name)!.Value.Trim();

    private static decimal Money(XElement parent, string name) => XmlConvert.ToDecimal(Value(parent, name));

    private static string Money(decimal amount) => amount.ToString("0.00", CultureInfo.InvariantCulture);

    private static ProposalXmlInvestigator Investigator(XElement e) =>
        new(Value(e, "FullName"), Value(e, "Email"), Value(e, "OrganisationCode"));

    private static XElement Investigator(string name, ProposalXmlInvestigator i) => new(Ns + name,
        new XElement(Ns + "FullName", i.FullName),
        new XElement(Ns + "Email", i.Email),
        new XElement(Ns + "OrganisationCode", i.OrganisationCode));
}
