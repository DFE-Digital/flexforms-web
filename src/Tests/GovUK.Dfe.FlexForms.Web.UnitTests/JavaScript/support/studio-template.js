// The template the Template Studio tests open: a task with three pages (a yes/no question, a trust name and notes)
// and a task with a repeatable list of contacts.
'use strict';

function page(pageId, title, order, field) {
    return { pageId, slug: pageId, title, description: '', pageOrder: order, returnToSummaryPage: false, fields: [field] };
}

function required(message) {
    return [{ type: 'required', rule: true, message }];
}

function studioTemplate() {
    return {
        templateId: 'studio-template',
        templateName: 'Studio template',
        description: 'Used by the Template Studio script tests.',
        taskGroups: [{
            groupId: 'studio-section', groupName: 'Studio section', groupOrder: 1, groupStatus: 'NotStarted',
            tasks: [{
                taskId: 'studio-details', taskName: 'Studio details', taskOrder: 1, taskStatus: 'NotStarted',
                pages: [
                    page('has-trust', 'Is there a trust?', 1, {
                        fieldId: 'hasTrust', type: 'radios', order: 1, label: { value: 'Is there a trust?' },
                        options: [{ value: 'yes', label: 'Yes' }, { value: 'no', label: 'No' }],
                        validations: required('Select yes if there is a trust')
                    }),
                    page('trust-name', 'Trust name', 2, {
                        fieldId: 'trustName', type: 'text', order: 1, label: { value: 'Trust name' },
                        validations: required('Enter the trust name')
                    }),
                    page('notes', 'Notes', 3, { fieldId: 'notes', type: 'text-area', order: 1, required: false, label: { value: 'Notes' } })
                ]
            }, {
                taskId: 'studio-contacts', taskName: 'Studio contacts', taskOrder: 2, taskStatus: 'NotStarted', pages: null,
                summary: {
                    mode: 'multiCollectionFlow',
                    flows: [{
                        flowId: 'contacts-flow', title: 'Contacts', fieldId: 'contacts', addButtonLabel: 'Add a contact',
                        itemKind: 'contact', itemKindPlural: 'contacts', itemTitleBinding: 'contactName', minItems: 1, tableType: 'card',
                        addItemMessage: '{contactName} has been added', deleteItemMessage: '{contactName} has been removed',
                        pages: [page('contact', 'Contact', 1, {
                            fieldId: 'contactName', type: 'text', order: 1, label: { value: 'Contact name' },
                            validations: required("Enter the contact's name")
                        })]
                    }]
                }
            }]
        }],
        conditionalLogic: []
    };
}

module.exports = { studioTemplate };
